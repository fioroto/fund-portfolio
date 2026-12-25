using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Shared;

public sealed class AssetKeyTests
{
    [Fact]
    public void Reads_like_what_it_identifies()
    {
        Assert.Equal("EQUITY|PETR4", AssetKey.Equity("PETR4").Value);
        Assert.Equal("BOND|210100|2028-09-01", AssetKey.Bond("210100", new DateOnly(2028, 9, 1)).Value);
        Assert.Equal("DEBENTURE|RENTA5", AssetKey.Debenture("RENTA5").Value);
        Assert.Equal("FUND|10406511000161", AssetKey.Fund(Cnpj.Parse("10.406.511/0001-61")).Value);
    }

    [Fact]
    public void Ignores_case_accents_and_repeated_spaces() =>
        Assert.Equal(AssetKey.Create("OTHER", "Precatório  Federal "), AssetKey.Create("OTHER", "PRECATORIO FEDERAL"));

    [Fact]
    public void Skips_empty_parts() => Assert.Equal("OTHER|A|B", AssetKey.Create("OTHER", "A", null, " ", "B").Value);

    [Fact]
    public void Shortens_a_long_text_without_mixing_two_assets()
    {
        var common = new string('X', AssetKey.MaxLength);
        var first = AssetKey.Create("OTHER", common + "1");
        var second = AssetKey.Create("OTHER", common + "2");

        Assert.NotEqual(first, second);
        Assert.All([first, second], key => Assert.InRange(key.Value.Length, 1, AssetKey.MaxLength));
    }

    [Fact]
    public void Leaves_room_for_the_mark_of_a_short_position()
    {
        foreach (var length in Enumerable.Range(AssetKey.MaxLength - 20, 40))
        {
            Assert.InRange(AssetKey.Create("OPTION", new string('X', length)).ToShort().Value.Length, 1, AssetKey.MaxLength);
        }
    }

    [Fact]
    public void A_short_position_is_another_asset_that_leads_back_to_the_first()
    {
        var asset = AssetKey.Equity("VALE3");

        Assert.False(asset.IsShort);
        Assert.True(asset.ToShort().IsShort);
        Assert.Equal(asset, asset.ToShort().Underlying);
    }

    [Fact]
    public void Tells_which_fund_is_held()
    {
        var cnpj = Cnpj.Parse("10406511000161");

        Assert.Equal(cnpj, AssetKey.Fund(cnpj).HeldFund);
        Assert.Null(AssetKey.Equity("BOVA11").HeldFund);
    }

    [Fact]
    public void Tells_the_maturity_when_there_is_one()
    {
        Assert.Equal(new DateOnly(2028, 9, 1), AssetKey.Bond("210100", new DateOnly(2028, 9, 1)).MaturityDate);
        Assert.Null(AssetKey.Bond("210100", null).MaturityDate);
        Assert.Null(AssetKey.Repo.MaturityDate);
    }
}
