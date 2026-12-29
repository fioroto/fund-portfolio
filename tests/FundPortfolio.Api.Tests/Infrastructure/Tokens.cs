using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FundPortfolio.Api.Tests.Infrastructure;

/// <summary>Gives access tokens, in the place of Microsoft Entra ID.</summary>
internal static class Tokens
{
    private const string Issuer = "tests";
    private const string Audience = "fund-portfolio";
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    /// <summary>What the API needs to know about who gives the tokens.</summary>
    public static readonly IReadOnlyDictionary<string, string> Settings = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
        ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Audience,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
    };

    public static string Create(string role = AccessControl.Role, string audience = Audience, TimeSpan? lifetime = null, byte[]? key = null)
    {
        var expires = DateTime.UtcNow + (lifetime ?? TimeSpan.FromMinutes(5));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            IssuedAt = expires.AddHours(-1),
            NotBefore = expires.AddHours(-1),
            Expires = expires,
            // The way that Microsoft Entra ID writes the roles of a program.
            Claims = new Dictionary<string, object>(StringComparer.Ordinal) { ["roles"] = new[] { role } },
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key ?? Key), SecurityAlgorithms.HmacSha256),
        });
    }
}
