using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class FollowedFundsTests
{
    private static readonly Cnpj Feeder = Cnpj.Parse("13143665000104");
    private static readonly Cnpj Master = Cnpj.Parse("20485420000112");
    private static readonly Cnpj Cash = Cnpj.Parse("09215250000113");
    private static readonly Cnpj Etf = Cnpj.Parse("10406511000161");
    private static readonly Cnpj Fii = Cnpj.Parse("25382606000160");
    private static readonly Cnpj Stranger = Cnpj.Parse("59172415000195");

    private static readonly Dictionary<Cnpj, CdaFund> Delivered = new[] { Feeder, Master, Cash, Etf, Stranger }
        .ToDictionary(cnpj => cnpj, cnpj => new CdaFund(cnpj, "FUND", 1, IsEtf: cnpj == Etf));

    [Fact]
    public void Follows_the_funds_inside_the_funds_of_the_list()
    {
        var followed = FollowedFunds.Find([Feeder], Delivered, [(Feeder, Master), (Master, Cash), (Stranger, Etf)]);

        Assert.Equal([Feeder, Master, Cash], followed);
    }

    [Fact]
    public void An_etf_is_only_followed_when_it_is_on_the_list()
    {
        Assert.Equal([Feeder], FollowedFunds.Find([Feeder], Delivered, [(Feeder, Etf)]));
        Assert.Equal([Etf], FollowedFunds.Find([Etf], Delivered, []));
    }

    [Fact]
    public void Ignores_funds_that_did_not_deliver_and_funds_that_hold_each_other()
    {
        Assert.Equal([Feeder, Master], FollowedFunds.Find([Feeder, Fii], Delivered, [(Feeder, Master), (Master, Feeder), (Feeder, Fii)]));
    }
}
