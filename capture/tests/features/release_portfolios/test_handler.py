from collections.abc import Iterable, Sequence
from datetime import date, timedelta
from decimal import Decimal

import pytest

from fund_capture.features.release_portfolios.handler import ReleaseLimits, release_portfolios
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    BlockedPortfolio,
    BlockReason,
    Delivery,
    ExpandedPortfolio,
    ImportedMonth,
    ListedFund,
    Portfolio,
    PortfolioRecord,
    Presentation,
    ReleasedPortfolio,
)
from fund_capture.shared.months import end_of_month
from tests.support.portfolios import Number, decimal, holding, portfolio

SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)
FEBRUARY = date(2027, 2, 28)
FUND, OTHER_FUND = Cnpj("19909560000191"), Cnpj("10406511000161")
SHARE = holding(asset_key.equity("PETR4"), 900)._replace(weight=Decimal(90))


def expand(
    declared: Portfolio, *, unavailable: Number = 0, hidden: Number = 0, hidden_until: date | None = None
) -> ExpandedPortfolio:
    return ExpandedPortfolio(
        cnpj=declared.cnpj,
        reference_date=declared.reference_date,
        hidden_percentage=decimal(hidden),
        hidden_until=hidden_until,
        undetailed_percentage=Decimal(10) - decimal(hidden),
        unavailable_percentage=decimal(unavailable),
        presentation=Presentation.HOLDINGS,
        holdings=(SHARE,),
    )


def release(
    declared: Sequence[Portfolio],
    expanded: Iterable[ExpandedPortfolio] = (),
    *,
    also_delivered: Iterable[tuple[date, Cnpj]] = (),
    limits: ReleaseLimits | None = None,
) -> list[PortfolioRecord]:
    """Judges the months that have some portfolio. ``also_delivered`` is about the ones that only give context."""
    months: dict[date, list[Portfolio]] = {}
    deliveries: dict[date, dict[Cnpj, Delivery]] = {}
    for item in declared:
        months.setdefault(item.reference_date, []).append(item)
    delivered = [(item.reference_date, item.cnpj) for item in declared]
    for month, cnpj in [*delivered, *also_delivered]:
        deliveries.setdefault(month, {})[cnpj] = Delivery(cnpj, "FUND", Decimal(1000), is_etf=False)
    return release_portfolios(
        [ImportedMonth(month, months[month], []) for month in sorted(months)],
        expanded,
        deliveries,
        [ListedFund(FUND)],
        limits or ReleaseLimits(),
    )


def test_a_good_portfolio_is_released_with_what_the_screen_shows() -> None:
    declared = portfolio(FUND, name="ISHARES S&P 500", net_asset_value=5000, is_etf=True)

    records = release([declared], [expand(declared, unavailable=7, hidden=5, hidden_until=FEBRUARY)])

    assert records == [
        ReleasedPortfolio(
            cnpj=FUND,
            reference_date=NOVEMBER,
            fund_name="ISHARES S&P 500",
            net_asset_value=Decimal(5000),
            hidden_percentage=Decimal(5),
            hidden_until=FEBRUARY,
            undetailed_percentage=Decimal(5),
            presentation=Presentation.HOLDINGS,
            display_until=date(2027, 4, 30),
            holdings=(SHARE,),
        )
    ]


@pytest.mark.parametrize(("unavailable", "is_released"), [("20", True), ("20.000001", False), ("100", False)])
def test_up_to_the_limit_it_is_released(unavailable: str, is_released: bool) -> None:
    declared = portfolio(FUND)

    (record,) = release([declared], [expand(declared, unavailable=Decimal(unavailable), hidden_until=FEBRUARY)])

    assert isinstance(record, ReleasedPortfolio) == is_released


def test_a_portfolio_that_hides_too_much_says_until_when() -> None:
    declared = portfolio(FUND)

    records = release([declared], [expand(declared, unavailable=62.5, hidden=60, hidden_until=FEBRUARY)])

    assert records == [
        BlockedPortfolio(FUND, NOVEMBER, "FUND", BlockReason.HIDDEN, "62.50 % of the portfolio is hidden.", FEBRUARY)
    ]


def test_a_stricter_limit_takes_the_portfolio_back() -> None:
    declared = portfolio(FUND)
    expanded = [expand(declared, unavailable=17, hidden_until=FEBRUARY)]

    (loose,) = release([declared], expanded)
    (strict,) = release([declared], expanded, limits=ReleaseLimits(max_unavailable=Decimal("0.05")))

    assert isinstance(loose, ReleasedPortfolio)
    assert isinstance(strict, BlockedPortfolio)


def test_a_rejected_portfolio_is_never_released_whatever_the_limit() -> None:
    reason = "The weights add up to 48.42 % of the net asset value."

    records = release([portfolio(FUND, rejection_reason=reason)], limits=ReleaseLimits(max_unavailable=Decimal(1)))

    assert records == [BlockedPortfolio(FUND, NOVEMBER, "FUND", BlockReason.REJECTED, reason)]


def test_only_the_funds_of_the_list_have_a_record() -> None:
    declared = [portfolio(FUND), portfolio(OTHER_FUND)]

    records = release(declared, map(expand, declared))

    assert [record.cnpj for record in records] == [FUND]


def test_a_fund_that_stops_delivering_is_only_late_when_a_newer_month_has_portfolios() -> None:
    october, november, december = (portfolio(OTHER_FUND, month=end_of_month(NOVEMBER, age)) for age in (-1, 0, 1))
    delivered = [(OCTOBER, FUND)]

    # In December the managers are still delivering November.
    assert release([october, november], also_delivered=delivered) == []
    assert release([october, november, december], also_delivered=delivered) == [
        BlockedPortfolio(FUND, NOVEMBER, "FUND", BlockReason.NOT_DELIVERED)
    ]


def test_a_month_that_only_gives_context_counts_as_a_delivery_and_has_no_record() -> None:
    october, november = portfolio(OTHER_FUND, month=OCTOBER), portfolio(OTHER_FUND)

    records = release([october, november], also_delivered=[(date(2026, 8, 31), FUND)])

    # September is not here, and October is late.
    assert [(record.reference_date, type(record)) for record in records] == [(OCTOBER, BlockedPortfolio)]


def test_a_fund_that_never_delivered_has_no_record() -> None:
    assert release([portfolio(OTHER_FUND, month=OCTOBER), portfolio(OTHER_FUND)]) == []


def test_a_portfolio_with_late_funds_inside_waits_for_them() -> None:
    october, november = portfolio(FUND, month=OCTOBER), portfolio(FUND)
    expanded = [expand(october, unavailable=99.489798), expand(november, unavailable=99.489798)]

    # They may still deliver November.
    assert release([october, november], expanded) == [
        BlockedPortfolio(
            FUND, OCTOBER, "FUND", BlockReason.NOT_DELIVERED, "99.49 % of the portfolio is in funds that are late."
        )
    ]


@pytest.mark.parametrize(
    ("is_etf", "month", "expected"),
    [
        (True, date(2026, 9, 30), date(2027, 2, 28)),
        (True, date(2026, 11, 30), date(2027, 4, 30)),
        (False, date(2026, 6, 30), date(2027, 2, 28)),
        (False, date(2026, 11, 30), date(2027, 7, 31)),
    ],
)
def test_an_etf_leaves_the_screen_sooner_than_a_fund_that_may_hide_for_180_days(
    is_etf: bool, month: date, expected: date
) -> None:
    assert display_until(is_etf, month) == expected


@pytest.mark.parametrize(("is_etf", "days_hidden"), [(True, 90), (False, 180)])
def test_a_portfolio_stays_on_the_screen_until_the_hidden_one_after_it_opens(is_etf: bool, days_hidden: int) -> None:
    days_that_cvm_takes_to_remake_the_file = 7

    for age in range(48):
        month = end_of_month(date(2026, 1, 31), age)
        next_one_opens = end_of_month(month, 1) + timedelta(days=days_hidden)

        assert display_until(is_etf, month) >= next_one_opens + timedelta(days=days_that_cvm_takes_to_remake_the_file)


def display_until(is_etf: bool, month: date) -> date:
    declared = portfolio(FUND, month=month, is_etf=is_etf)
    (record,) = release([declared], [expand(declared)])
    assert isinstance(record, ReleasedPortfolio)
    return record.display_until
