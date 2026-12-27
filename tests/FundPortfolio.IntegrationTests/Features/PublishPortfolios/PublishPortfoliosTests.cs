using FundPortfolio.Ingestion.Features.PublishPortfolios;
using FundPortfolio.IntegrationTests.Infrastructure;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.IntegrationTests.Features.PublishPortfolios;

/// <summary>Runs the whole program and reads what the API reads.</summary>
public sealed class PublishPortfoliosTests(Containers containers)
{
    private const string October = "cda_fi_202610.zip";
    private const string November = "cda_fi_202611.zip";

    [Fact]
    public async Task The_api_reads_the_portfolio_with_names_weights_and_the_funds_inside_opened()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.FeederFund);
        await system.UseRoleAsync("ingestion_writer");

        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal([(CdaExcerpt.FeederFund, 16, "Holdings"), (CdaExcerpt.Ivvb11, 2, "SingleAsset")], await system.QueryAsync<(string, int, string)>(
            "select Cnpj, AssetCount, Presentation from pub.vw_CurrentPortfolio where ReferenceDate = '2026-11-30' order by Cnpj;"));
        Assert.Equal(
            [("iShares Core SP500", 99.873317m), ("Caixa e valores a liquidar", 0.126683m)],
            await system.QueryAsync<(string, decimal)>(
                "select AssetName, Weight from pub.vw_LookThroughHolding where Cnpj = @cnpj order by SortOrder;", new { cnpj = CdaExcerpt.Ivvb11 }));

        const string Largest = "select top (1) HeldFundCnpj from pub.{0} where Cnpj = @cnpj order by SortOrder;";
        var feeder = new { cnpj = CdaExcerpt.FeederFund };
        Assert.Equal([CdaExcerpt.MasterFund], await system.QueryAsync<string>(Largest.Replace("{0}", "vw_DeclaredHolding", StringComparison.Ordinal), feeder));
        Assert.Equal(["09215250000113"], await system.QueryAsync<string>(Largest.Replace("{0}", "vw_LookThroughHolding", StringComparison.Ordinal), feeder));
    }

    /// <summary>Some managers write a number and the broker in the place of the name, and nothing else says what the asset is.</summary>
    [Fact]
    public async Task The_api_knows_when_the_file_does_not_say_which_assets_these_are()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        await system.UseRoleAsync("ingestion_writer");
        system.Cvm.Publish(November, CdaExcerpt.Load()
            .Replace(";9000032;;2014-04-28;;;ISHARES CORE SP500;", ";82;;2014-04-28;;;BROKERNAMECU;")
            .ToZip());

        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Unidentified"], await system.QueryAsync<string>("select Presentation from pub.vw_CurrentPortfolio;"));

        system.Cvm.Publish(November, CdaExcerpt.Load().ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["SingleAsset"], await system.QueryAsync<string>("select Presentation from pub.vw_CurrentPortfolio;"));
    }

    [Fact]
    public async Task Running_again_does_not_publish_again()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.FeederFund);
        await system.RunAsync("ingest");
        var before = await system.QueryAsync<DateTime>("select PublishedAt from portfolio.Publication order by Cnpj;");

        Assert.True(await system.RunAsync("ingest"));
        Assert.True(await system.RunAsync("reprocess"));

        Assert.Equal(before, await system.QueryAsync<DateTime>("select PublishedAt from portfolio.Publication order by Cnpj;"));
    }

    [Fact]
    public async Task What_a_master_hides_keeps_the_feeder_in_the_last_open_month()
    {
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.FeederFund);
        system.Cvm.Publish(November, CdaExcerpt.Load()
            .Replace("80340631.35", "30340631.35")
            .AddLine("cda_fi_CONFID", "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC")
            .AddLine("cda_fi_CONFID", "CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Ações;0.00;0.00;50000000.00;;2099-02-28")
            .ToZip());

        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Hidden 2026-10-31 2099-02-28"], await CoverageAsync(system));

        // CVM remakes the month when the manager opens it.
        system.Cvm.Publish(November, CdaExcerpt.Load().ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-11-30 "], await CoverageAsync(system));
        Assert.Equal([("2026-10-31", 16), ("2026-11-30", 16)], await system.QueryAsync<(string, int)>(
            "select convert(char(10), ReferenceDate, 23), count(*) from pub.vw_HoldingHistory group by ReferenceDate order by ReferenceDate;"));
    }

    [Fact]
    public async Task An_etf_that_hides_everything_is_hidden_even_if_no_month_was_ever_open()
    {
        const string NewEtf = "68910788000107";
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.Ivvb11, NewEtf);
        system.Cvm.Publish(November, HideIvvb11("8272629586", "2099-02-28")
            .AddLine("cda_fie_CONFID", "CLASSES FIIM;68.910.788/0001-07;LETO IDEX CDI MARGEM;2026-11-30;1400623;Debêntures;;;148076321;;2099-02-28")
            .ToZip());

        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal(["Hidden 2026-10-31 2099-02-28", "Hidden  2099-02-28"], await CoverageAsync(system));
        Assert.Equal([CdaExcerpt.Ivvb11], await system.QueryAsync<string>("select Cnpj from pub.vw_CurrentPortfolio;"));
    }

    [Fact]
    public async Task While_the_newer_months_are_hidden_the_screen_can_say_when_the_next_one_opens()
    {
        var october = new DateOnly(2026, 10, 31);
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.Ivvb11);
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "3";
        system.Cvm.Publish("cda_fi_202609.zip", CdaExcerpt.Load().MoveTo(new DateOnly(2026, 9, 30)).ToZip());
        system.Cvm.Publish(October, HideIvvb11("8100000000", "2099-01-29").MoveTo(october).ToZip());
        system.Cvm.Publish(November, HideIvvb11("8272629586", "2099-02-28").ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Hidden 2026-09-30 2099-01-29"], await CoverageAsync(system));

        // The day has passed and CVM has not remade the file: no date to promise.
        system.Cvm.Publish(October, HideIvvb11("8100000000", "2026-12-01").MoveTo(october).ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Hidden 2026-09-30 "], await CoverageAsync(system));

        system.Cvm.Publish(October, CdaExcerpt.Load().MoveTo(october).ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Hidden 2026-10-31 2099-02-28"], await CoverageAsync(system));
    }

    [Fact]
    public async Task A_portfolio_that_does_not_add_up_keeps_the_last_good_one_on_the_screen()
    {
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.Ivvb11);
        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8272629586.85", "4000000000.00").ToZip());

        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal(["Rejected 2026-10-31 "], await CoverageAsync(system));
    }

    [Fact]
    public async Task A_portfolio_leaves_the_screen_when_the_manager_replaces_it_by_one_that_does_not_add_up()
    {
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.Ivvb11);
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-11-30 "], await CoverageAsync(system));

        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8272629586.85", "4000000000.00").ToZip());
        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal(["Rejected 2026-10-31 "], await CoverageAsync(system));
        Assert.Equal(["2026-10-31"], await system.QueryAsync<string>("select distinct convert(char(10), ReferenceDate, 23) from pub.vw_HoldingHistory;"));
    }

    [Fact]
    public async Task Only_the_second_month_without_a_portfolio_counts_as_not_delivered()
    {
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.Bova11, CdaExcerpt.Ivvb11);
        system.Cvm.Publish(November, CdaExcerpt.Load().RemoveFund(CdaExcerpt.Ivvb11).ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-11-30 ", "Open 2026-10-31 "], await CoverageAsync(system));

        // Unless the portfolio before that one is too old for the screen.
        await system.ExecuteAsync("update portfolio.Publication set DisplayUntil = ReferenceDate where ReferenceDate = '2026-10-31';");
        Assert.Equal(["Open 2026-11-30 ", "NotDelivered  "], await CoverageAsync(system));

        system.Clock.Now = system.Clock.Now.AddMonths(1);
        system.Cvm.Publish("cda_fi_202612.zip", CdaExcerpt.Load().MoveTo(new DateOnly(2026, 12, 31)).RemoveFund(CdaExcerpt.Ivvb11).ToZip());
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-12-31 ", "NotDelivered 2026-10-31 "], await CoverageAsync(system));
    }

    [Fact]
    public async Task A_fund_that_is_not_in_the_files_is_not_found_and_neither_is_what_is_not_a_CNPJ()
    {
        var system = await CreateAsync(CdaExcerpt.Bova11, "00000000000191", "TO BE DEFINED");

        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal(["NotFound  ", "NotFound  ", "Open 2026-11-30 "], await CoverageAsync(system));
        Assert.Equal([CdaExcerpt.Bova11], await system.QueryAsync<string>("select Cnpj from pub.vw_CurrentPortfolio;"));
    }

    [Fact]
    public async Task A_portfolio_waits_until_everything_in_it_has_a_name()
    {
        var system = await CreateAsync(CdaExcerpt.FeederFund);
        Assert.True(await system.RunAsync("ingest"));

        // The quota is only in the portfolio as declared: what the master holds takes its place in the other.
        await system.ExecuteAsync("delete portfolio.Publication; delete portfolio.Asset where HeldFundCnpj = @cnpj;", new { cnpj = CdaExcerpt.MasterFund });
        Assert.True(await system.RunAsync<PublishPortfoliosHandler>());
        Assert.Empty(await system.QueryAsync<string>("select Cnpj from pub.vw_CurrentPortfolio;"));

        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal([CdaExcerpt.FeederFund], await system.QueryAsync<string>("select Cnpj from pub.vw_CurrentPortfolio;"));
    }

    [Fact]
    public async Task A_problem_with_the_companies_does_not_hold_the_portfolios_back()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        Assert.True(await system.RunAsync("ingest"));

        system.Cvm.Publish("fre_cia_aberta_2026.zip", "<!DOCTYPE html>"u8.ToArray());
        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8272629586.85", "8272629586.95").ToZip());
        Assert.False(await system.RunAsync("ingest"));

        Assert.Equal([8272629586.95m], await system.QueryAsync<decimal>("select MarketValue from pub.vw_LookThroughHolding where SortOrder = 1;"));
    }

    [Fact]
    public async Task An_old_portfolio_leaves_the_screen_by_itself_and_stays_in_the_history()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-11-30 "], await CoverageAsync(system));

        // As if the program had stopped running: its last day on the screen was 30 November 2026.
        await system.ExecuteAsync("update portfolio.Publication set DisplayUntil = ReferenceDate;");

        Assert.Equal(["Outdated  "], await CoverageAsync(system));
        foreach (var view in new[] { "vw_CurrentPortfolio", "vw_LookThroughHolding", "vw_DeclaredHolding" })
        {
            Assert.Equal([0], await system.QueryAsync<int>($"select count(*) from pub.{view};"));
        }

        Assert.Equal([2], await system.QueryAsync<int>("select count(*) from pub.vw_HoldingHistory;"));
        Assert.True(await system.RunAsync("ingest"));
        Assert.Equal(["Open 2026-11-30 "], await CoverageAsync(system));
    }

    [Fact]
    public async Task A_stricter_limit_takes_the_portfolio_back()
    {
        var system = await CreateWithTwoMonthsAsync(CdaExcerpt.FeederFund);
        system.Cvm.Publish(November, CdaExcerpt.Load()
            .Replace("80340631.35", "63253635.27")
            .AddLine("cda_fi_CONFID", "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC")
            .AddLine("cda_fi_CONFID", "CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Ações;0.00;0.00;17086996.08;;2099-02-28")
            .ToZip());
        await system.RunAsync("ingest");
        Assert.Equal(["Open 2026-11-30 "], await CoverageAsync(system));

        system.Settings["PublishPortfolios:MaxUnavailable"] = "0.05";
        Assert.True(await system.RunAsync("ingest"));

        Assert.Equal(["Hidden 2026-10-31 2099-02-28"], await CoverageAsync(system));
    }

    private static CdaExcerpt HideIvvb11(string netAssetValue, string until) => CdaExcerpt.Load()
        .RemoveFund(CdaExcerpt.Ivvb11)
        .AddLine("cda_fie_CONFID", "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;ID_DOC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC")
        .AddLine("cda_fie_CONFID", $"CLASSES FIIM;19.909.560/0001-91;ISHARES S&P 500;2026-11-30;1400000;Investimento no Exterior;;;{netAssetValue};;{until}");

    private static Task<IReadOnlyList<string>> CoverageAsync(IngestionSystem system) => system.QueryAsync<string>(
        "select concat(Status, ' ', CurrentReferenceDate, ' ', HiddenUntil) from pub.vw_Coverage order by Cnpj;");

    private async Task<IngestionSystem> CreateWithTwoMonthsAsync(params string[] fundList)
    {
        var system = await CreateAsync(fundList);
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "2";
        system.Cvm.Publish(October, CdaExcerpt.Load().MoveTo(new DateOnly(2026, 10, 31)).ToZip());
        return system;
    }

    private async Task<IngestionSystem> CreateAsync(params string[] fundList)
    {
        var system = await IngestionSystem.CreateAsync(containers);
        Assert.True(await system.RunAsync("migrate"));
        system.PublishExcerpt();
        foreach (var cnpj in fundList)
        {
            await system.AddFundAsync(cnpj);
        }

        return system;
    }
}
