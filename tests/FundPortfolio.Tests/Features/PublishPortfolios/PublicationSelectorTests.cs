using System.Globalization;
using FundPortfolio.Ingestion.Features.PublishPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.PublishPortfolios;

public sealed class PublicationSelectorTests
{
    private static readonly DateOnly August = new(2026, 8, 31);
    private static readonly DateOnly October = new(2026, 10, 31);
    private static readonly DateOnly November = new(2026, 11, 30);

    [Fact]
    public void The_last_good_month_goes_on_the_screen_and_the_others_are_history()
    {
        var publications = Select(Candidate(1, August), Candidate(2, October), Candidate(3, November));

        Assert.Equal([(August, 1, false), (October, 2, false), (November, 3, true)], publications);
    }

    [Fact]
    public void A_month_that_the_manager_hides_leaves_the_previous_one_on_the_screen()
    {
        var publications = Select(Candidate(1, August), Candidate(2, October, unavailable: 20.000001m), Candidate(3, November, unavailable: 100));

        Assert.Equal([(August, 1, true)], publications);
    }

    [Fact]
    public void Up_to_the_limit_it_is_published()
    {
        Assert.Equal([(November, 1, true)], Select(Candidate(1, November, unavailable: 20)));
    }

    [Fact]
    public void A_correction_takes_the_place_of_the_version_before_it()
    {
        Assert.Equal([(November, 2, true)], Select(Candidate(2, November, version: 2), Candidate(1, November, version: 1)));
    }

    [Fact]
    public void What_the_manager_hides_after_showing_it_leaves_the_screen()
    {
        var publications = Select(Candidate(1, October), Candidate(2, November, version: 1), Candidate(3, November, version: 2, unavailable: 60));

        Assert.Equal([(October, 1, true)], publications);
    }

    [Fact]
    public void A_month_leaves_the_screen_when_its_newest_version_is_rejected()
    {
        var publications = Select(Candidate(1, October), Candidate(2, November, version: 1), Candidate(null, November, version: 2, unavailable: 100));

        Assert.Equal([(October, 1, true)], publications);
        Assert.Equal([(November, 3, true)], Select(Candidate(null, November, version: 1, unavailable: 100), Candidate(3, November, version: 2)));
    }

    [Fact]
    public void A_rejected_portfolio_is_never_published_whatever_the_limit()
    {
        var rejected = Candidate(null, November, unavailable: 100);

        Assert.Empty(PublicationSelector.Select([rejected], new PublishPortfoliosOptions { MaxUnavailable = 1 }));
    }

    [Fact]
    public void The_same_version_is_replaced_when_a_fund_inside_it_changes()
    {
        Assert.Equal([(November, 8, true)], Select(Candidate(7, November), Candidate(8, November)));
    }

    [Fact]
    public void Waits_for_the_names()
    {
        Assert.Equal([(October, 1, true)], Select(Candidate(1, October), Candidate(2, November) with { HasAllNames = false }));
        Assert.Equal([(November, 1, true)], Select(Candidate(1, November), Candidate(2, November, version: 2) with { HasAllNames = false }));
    }

    [Fact]
    public void Each_fund_has_its_own_month()
    {
        var publications = PublicationSelector.Select(
            [Candidate(1, November), Candidate(2, August) with { Cnpj = Cnpj.Parse("10406511000161") }], new PublishPortfoliosOptions());

        Assert.All(publications, publication => Assert.True(publication.IsCurrent));
        Assert.Equal(2, publications.Count);
    }

    [Theory]
    [InlineData(true, "2026-09-30", "2027-02-28")]
    [InlineData(true, "2026-11-30", "2027-04-30")]
    [InlineData(false, "2026-06-30", "2027-02-28")]
    [InlineData(false, "2026-11-30", "2027-07-31")]
    public void An_etf_leaves_the_screen_sooner_than_a_fund_that_may_hide_for_180_days(bool isEtf, string referenceDate, string displayUntil)
    {
        var candidate = Candidate(1, DateOnly.Parse(referenceDate, CultureInfo.InvariantCulture)) with { IsEtf = isEtf };

        var publication = Assert.Single(PublicationSelector.Select([candidate], new PublishPortfoliosOptions()));

        Assert.Equal(DateOnly.Parse(displayUntil, CultureInfo.InvariantCulture), publication.DisplayUntil);
    }

    [Theory]
    [InlineData(true, 90)]
    [InlineData(false, 180)]
    public void A_portfolio_stays_on_the_screen_until_the_hidden_one_after_it_opens(bool isEtf, int daysHidden)
    {
        const int DaysThatCvmTakesToRemakeTheFile = 7;
        var firstDays = Enumerable.Range(0, 48).Select(new DateOnly(2026, 1, 1).AddMonths);

        Assert.All(firstDays, firstDay =>
        {
            var candidate = Candidate(1, firstDay.AddMonths(1).AddDays(-1)) with { IsEtf = isEtf };
            var nextOneOpens = firstDay.AddMonths(2).AddDays(-1 + daysHidden);

            var publication = Assert.Single(PublicationSelector.Select([candidate], new PublishPortfoliosOptions()));

            Assert.InRange(publication.DisplayUntil, nextOneOpens.AddDays(DaysThatCvmTakesToRemakeTheFile), DateOnly.MaxValue);
        });
    }

    private static IEnumerable<(DateOnly, int, bool)> Select(params Candidate[] candidates) =>
        PublicationSelector.Select(candidates, new PublishPortfoliosOptions())
            .Select(publication => (publication.ReferenceDate, publication.LookThroughPortfolioId, publication.IsCurrent));

    private static Candidate Candidate(int? lookThroughPortfolioId, DateOnly referenceDate, int version = 1, decimal unavailable = 0) => new()
    {
        Cnpj = Cnpj.Parse("19909560000191"),
        IsEtf = true,
        ReferenceDate = referenceDate,
        PortfolioId = version,
        Version = version,
        LookThroughPortfolioId = lookThroughPortfolioId,
        UnavailablePercentage = unavailable,
        HasAllNames = true,
    };
}
