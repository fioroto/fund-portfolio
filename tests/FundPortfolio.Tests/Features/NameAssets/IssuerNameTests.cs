using FundPortfolio.Ingestion.Features.NameAssets;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class IssuerNameTests
{
    [Theory]
    [InlineData("BCO DAYCOVAL S/A", "Banco Daycoval")]
    [InlineData("PORTOSEG S/A - CREDITO, FINANCIAMENTO E INVESTIMENTO", "Portoseg")]
    [InlineData("MERCADO CREDITO SO. CR. FINAN. E IN", "Mercado Crédito")]
    [InlineData("NBC BANK BRASIL SA BANCO MULTIPLO", "NBC Bank Brasil")]
    [InlineData("*** A Definir ***", null)]
    [InlineData("SEM DEFINICAO", null)]
    public void Keeps_what_people_call_the_issuer(string text, string? expected) => Assert.Equal(expected, Choose((text, 1)));

    [Fact]
    public void A_name_cut_by_the_system_of_the_manager_gives_way_to_the_whole_one()
    {
        Assert.Equal("Banco C6 Consignado", Choose(("BANCO C6 CONSIG", 90), ("BANCO C6 CONSIGNADO S.A.", 3)));
        Assert.Equal("Banco C6 Consig", Choose(("BANCO C6 CONSIG", 90)));
        Assert.Equal("Banco C6", Choose(("BANCO C6 S.A.", 90), ("BANCO C6 CONSIGNADO S.A.", 3)));
    }

    private static string? Choose(params (string Name, int Funds)[] names) =>
        IssuerName.Choose(new Declarations(names.Select(name => new Declaration(
            AssetKey.Create("DEPOSIT", "CDB"), AssetType.BankDeposit, "CDB/ RDB", null, null, null, null, name.Name, null, null, null, null, null, null, new DateOnly(2026, 11, 30), name.Funds))));
}
