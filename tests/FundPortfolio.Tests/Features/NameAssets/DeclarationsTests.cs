using FundPortfolio.Ingestion.Features.NameAssets;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class DeclarationsTests
{
    private static readonly DateOnly October = new(2026, 10, 31);
    private static readonly DateOnly November = new(2026, 11, 30);

    [Fact]
    public void The_name_in_use_is_the_one_of_the_latest_month()
    {
        var said = new Declarations([Say("ELETROBRAS", October, 500), Say("AXIA ENERGIA", November, 80), Say("ELETROBRAS", October, 20), Say(null, November, 900)]);

        Assert.Equal("AXIA ENERGIA", said.Latest(declaration => declaration.DeclaredName));
        Assert.Equal("ELETROBRAS", said.MostCommon(declaration => declaration.DeclaredName));
        Assert.Equal((1500, November), (said.FundCount, said.LastReferenceDate));
    }

    [Fact]
    public void Two_names_with_almost_the_same_votes_are_rivals()
    {
        var said = new Declarations([Say("CELUL IRANI", November, 60), Say("IRANI", November, 40), Say("IRANI PAPEL", November, 10), Say("RIGESA", October, 90)]);

        Assert.Equal(["CELUL IRANI", "IRANI"], said.LatestWithRivals(declaration => declaration.DeclaredName));
    }

    [Fact]
    public void A_tie_always_has_the_same_winner()
    {
        Declaration[] items = [Say("VALE S.A.", November, 5), Say("VALE", November, 5), Say("VALF", November, 5)];

        Assert.Equal("VALE", new Declarations(items).MostCommon(declaration => declaration.DeclaredName));
        Assert.Equal("VALE", new Declarations(items.Reverse()).MostCommon(declaration => declaration.DeclaredName));
        Assert.Equal("VALE", new Declarations(items.Reverse()).Latest(declaration => declaration.DeclaredName));
    }

    [Fact]
    public void Nobody_said_anything()
    {
        Assert.Null(Declarations.None.Latest(declaration => declaration.DeclaredName));
        Assert.Null(Declarations.None.MostCommon(declaration => declaration.MaturityDate));
        Assert.Equal(AssetType.Other, Declarations.None.Type);
    }

    private static Declaration Say(string? name, DateOnly month, int funds) =>
        new(AssetKey.Equity("AXIA3"), AssetType.Stock, null, "AXIA3", null, name, null, null, null, null, null, null, null, null, month, funds);
}
