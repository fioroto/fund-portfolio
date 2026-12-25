using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class KnownAssetsTests
{
    private static readonly AssetKey Bova11Fund = AssetKey.Fund(Cnpj.Parse("10406511000161"));

    private readonly KnownAssets _knownAssets = new();

    public KnownAssetsTests()
    {
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BPAC11"), AssetType.Unit, "BPAC11", "BTGP BANCO UNT N2"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Debenture("AEGPB7"), AssetType.Debenture, "AEGPB7", "DEB"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BOVA11").ToShort(), AssetType.Etf, "BOVA11"));
        _knownAssets.Observe(new IdentifiedAsset(Bova11Fund.ToShort(), AssetType.Etf, "BOVA11", "ISHARES IBOVESPA"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BOVA11"), AssetType.Etf, "BOVA11"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Foreign("VALE"), AssetType.Foreign, "VALE"));
    }

    [Theory]
    [InlineData("BPAC11", "EQUITY|BPAC11", nameof(Application.Share))]
    [InlineData("BPAC11 - BANCO BTG PACTUAL SA - BPAC11", "EQUITY|BPAC11", nameof(Application.Share))]
    [InlineData("AEGPB7 - AEGEA SANEAMENTO E PARTICIPACOES S.A. - AEGPB7", "DEBENTURE|AEGPB7", nameof(Application.Debenture))]
    [InlineData("DEB INCENT TRIBUTADA - AEGEA SANEAMENTO - aegpb7", "DEBENTURE|AEGPB7", nameof(Application.Debenture))]
    public void An_asset_filed_as_other_is_the_one_that_its_text_names(string text, string expectedKey, string expectedApplication)
    {
        var position = _knownAssets.Identify(Other(text));

        Assert.Equal((expectedKey, expectedApplication), (position.Asset.Key.Value, position.Application.ToString()));
        Assert.Equal((100m, 2m), (position.Value, position.Quantity));
    }

    [Theory]
    [InlineData("TFLE19")]
    [InlineData("VALE")]
    [InlineData("VALORES A PAGAR - POSIÇÃO VENDIDA DE BPAC11")]
    [InlineData("SWAP - BPAC11 X CDIE - 15/03/2027")]
    [InlineData("CRIPTOATIVOS")]
    public void Anything_else_stays_as_declared(string text)
    {
        var position = Other(text);

        Assert.Same(position, _knownAssets.Identify(position));
    }

    [Fact]
    public void A_share_among_the_liabilities_is_a_short_position()
    {
        var position = _knownAssets.Identify(Liability("BOVA11 - ISHARES BOVA CI - BOVA11"));

        // Of the two keys that ETFs have, the one with the CNPJ.
        Assert.Equal((Bova11Fund.ToShort(), Application.BorrowedShare, -100m), (position.Asset.Key, position.Application, position.Value));
        Assert.Equal(AssetKey.OtherLiability, _knownAssets.Identify(Liability("AEGPB7")).Asset.Key);
        Assert.Equal(AssetKey.OtherLiability, _knownAssets.Identify(Liability(null)).Asset.Key);
    }

    [Fact]
    public void A_line_with_a_proper_type_does_not_change()
    {
        var payable = new Position(new IdentifiedAsset(AssetKey.Payable, AssetType.Payable, Name: "BPAC11"), Application.Payable, -100, null);

        Assert.Same(payable, _knownAssets.Identify(payable));
    }

    private static Position Other(string text) =>
        new(new IdentifiedAsset(AssetKey.Create("OTHER", text), AssetType.Other, Name: text), Application.Other, 100, 2);

    private static Position Liability(string? text) =>
        new(new IdentifiedAsset(AssetKey.OtherLiability, AssetType.Payable, Name: text), Application.OtherLiability, -100, null);
}
