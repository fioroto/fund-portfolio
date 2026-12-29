using System.Globalization;
using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.ListPortfolios;

public sealed class ListPortfoliosTests(SqlServer server)
{
    /// <summary>What the program in Python needs to send only what changed.</summary>
    [Fact]
    public async Task Tells_the_hash_of_the_content_of_each_portfolio()
    {
        await using var api = await ApiSystem.StartAsync(server);
        Assert.Empty(await api.ReadListAsync("/portfolios"));
        await api.SaveAsync(Bodies.Portfolio(), month: Bodies.November);
        await api.SaveAsync(Bodies.Portfolio(), month: Bodies.October);
        var corrected = Bodies.Portfolio();
        corrected["contentHash"] = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
        await api.SaveAsync(corrected, month: Bodies.November);

        var portfolios = await api.ReadListAsync("/portfolios");

        Assert.Equal(
            [
                (Bodies.Bova11, Bodies.October, "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"),
                (Bodies.Bova11, Bodies.November, "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210"),
            ],
            portfolios.Select(item => ((string?)item!["cnpj"], (string?)item["referenceDate"], (string?)item["contentHash"])));
    }

    [Fact]
    public async Task Tells_when_each_portfolio_was_last_registered()
    {
        await using var api = await ApiSystem.StartAsync(server);

        await api.SaveAsync(Bodies.Portfolio());
        await AssertRegisteredNowAsync(api);

        await api.Database.ExecuteAsync("update portfolio.Portfolio set UpdatedAt = '2026-01-01';");
        await api.SaveAsync(Bodies.Portfolio());
        await AssertRegisteredNowAsync(api);
    }

    private static async Task AssertRegisteredNowAsync(ApiSystem api)
    {
        var portfolio = Assert.Single(await api.ReadListAsync("/portfolios"));
        var updatedAt = DateTimeOffset.Parse((string)portfolio!["updatedAt"]!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        Assert.Equal(TimeSpan.Zero, updatedAt.Offset);
        Assert.InRange(updatedAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }
}
