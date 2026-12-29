using System.Globalization;
using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.ListPortfolios;

public sealed class ListPortfoliosTests(SqlServer server)
{
    /// <summary>What the program in Python needs to send only what changed.</summary>
    [Fact]
    public async Task Tells_the_state_of_each_portfolio_and_the_hash_of_its_content()
    {
        await using var api = await ApiSystem.StartAsync(server);
        Assert.Empty(await api.ReadListAsync("/portfolios"));
        await api.SaveAsync(Bodies.Released(), month: Bodies.November);
        await api.SaveAsync(Bodies.Released(), month: Bodies.October);
        await api.SaveAsync(Bodies.Blocked("Hidden"), month: Bodies.November);

        var portfolios = await api.ReadListAsync("/portfolios");

        Assert.Equal(
            [
                (Bodies.Bova11, Bodies.October, true, null, "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"),
                (Bodies.Bova11, Bodies.November, false, "Hidden", "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210"),
            ],
            portfolios.Select(item => (
                (string?)item!["cnpj"], (string?)item["referenceDate"], (bool)item["isReleased"]!, (string?)item["blockReason"], (string?)item["contentHash"])));
    }

    [Fact]
    public async Task Tells_when_each_portfolio_was_registered()
    {
        await using var api = await ApiSystem.StartAsync(server);
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        await api.SaveAsync(Bodies.Released());

        var portfolio = Assert.Single(await api.ReadListAsync("/portfolios"));

        var updatedAt = DateTimeOffset.Parse((string)portfolio!["updatedAt"]!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        Assert.Equal(TimeSpan.Zero, updatedAt.Offset);
        Assert.InRange(updatedAt, before, before.AddMinutes(2));
    }
}
