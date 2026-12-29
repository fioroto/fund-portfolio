from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.expand_portfolios.look_through import ExpansionLimits, expand
from fund_capture.features.expand_portfolios.month_view import view_month
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import NET_CASH, REPO
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import ExpandedPortfolio, Holding, HoldingKind, Portfolio
from tests.support.portfolios import NOVEMBER, derivative, holding, lines, portfolio, quota

FUND = Cnpj("13143665000104")
MASTER = Cnpj("20485420000112")
CASH_FUND = Cnpj("09215250000113")
ETF = Cnpj("10406511000161")

PETROBRAS = asset_key.equity("PETR4")
VALE = asset_key.equity("VALE3")
GOLD_FUTURE = asset_key.create("FUTURE", "GLDZ26")
FEBRUARY = date(2027, 2, 28)


class Month:
    """The portfolios of the month, as the managers declared them."""

    def __init__(self) -> None:
        self.late_funds: set[Cnpj] = set()
        self._portfolios: dict[Cnpj, Portfolio] = {}

    def add(self, *portfolios: Portfolio) -> None:
        self._portfolios |= {portfolio.cnpj: portfolio for portfolio in portfolios}

    def expand(self, limits: ExpansionLimits | None = None) -> ExpandedPortfolio:
        view = view_month(NOVEMBER, self._portfolios.values(), self.late_funds)
        return expand(FUND, view, limits or ExpansionLimits())


@pytest.fixture
def month() -> Month:
    return Month()


def test_the_weight_multiplies(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 600), holding(asset_key.CASH, 400)),
        portfolio(MASTER, holding(PETROBRAS, 5_000), holding(VALE, 45_000), net_asset_value=50_000),
    )

    expanded = month.expand()

    assert lines(expanded.holdings) == [(VALE, 54, 540), (NET_CASH, 40, 400), (PETROBRAS, 6, 60)]
    assert (expanded.hidden_percentage, expanded.unavailable_percentage) == (0, 0)


def test_opens_until_the_last_level(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 1_000)),
        portfolio(MASTER, quota(CASH_FUND, 500), holding(PETROBRAS, 500)),
        portfolio(CASH_FUND, holding(REPO, 8_000), net_asset_value=8_000),
    )

    assert lines(month.expand().holdings) == [(PETROBRAS, 50, 500), (REPO, 50, 500)]


def test_the_same_asset_reached_by_two_paths_is_one_line(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 500), quota(CASH_FUND, 300), holding(PETROBRAS, 200, quantity=5)),
        portfolio(MASTER, holding(PETROBRAS, 900, quantity=20), quota(CASH_FUND, 100)),
        portfolio(CASH_FUND, holding(REPO, 1_000)),
    )

    expanded = month.expand()

    assert lines(expanded.holdings) == [(PETROBRAS, 65, 650), (REPO, 35, 350)]
    assert expanded.holdings[0].quantity is None


def test_what_is_outside_the_funds_keeps_its_quantity(month: Month) -> None:
    month.add(portfolio(FUND, holding(PETROBRAS, 1_000, quantity=25)))

    assert [item.quantity for item in month.expand().holdings] == [25]


def test_an_etf_stays_as_a_quota(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(ETF, 1_000)),
        portfolio(ETF, holding(PETROBRAS, 5_000), net_asset_value=5_000, is_etf=True),
    )

    assert lines(month.expand().holdings) == [(asset_key.fund(ETF), 100, 1_000)]


@pytest.mark.parametrize("rejection_reason", [None, "The weights add up to 48.42 % of the net asset value."])
def test_a_fund_without_a_good_portfolio_stays_as_a_quota(month: Month, rejection_reason: str | None) -> None:
    month.add(portfolio(FUND, quota(MASTER, 1_000)))
    if rejection_reason:
        month.add(portfolio(MASTER, rejection_reason=rejection_reason))

    expanded = month.expand()

    assert lines(expanded.holdings) == [(asset_key.fund(MASTER), 100, 1_000)]
    assert (expanded.unavailable_percentage, expanded.late_percentage) == (0, 0)


def test_a_late_fund_makes_the_portfolio_wait(month: Month) -> None:
    month.add(portfolio(FUND, quota(MASTER, 700), holding(VALE, 300)))
    month.late_funds.add(MASTER)

    expanded = month.expand()

    assert lines(expanded.holdings) == [(asset_key.fund(MASTER), 70, 700), (VALE, 30, 300)]
    assert (expanded.unavailable_percentage, expanded.late_percentage) == (70, 70)
    assert (expanded.unavailable_until, expanded.hidden_until) == (None, None)


def test_what_the_fund_inside_hides_is_hidden_here_too(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 500), holding(VALE, 500)),
        portfolio(
            MASTER,
            holding(PETROBRAS, 1_800),
            net_asset_value=2_000,
            hidden=10,
            gross_hidden=14,
            hidden_until=FEBRUARY,
        ),
    )

    expanded = month.expand()

    assert lines(expanded.holdings) == [(VALE, 50, 500), (PETROBRAS, 45, 450)]
    assert (expanded.hidden_percentage, expanded.hidden_until) == (5, FEBRUARY)
    assert (expanded.unavailable_percentage, expanded.unavailable_until, expanded.late_percentage) == (7, FEBRUARY, 0)


def test_a_fund_that_hides_too_much_stays_as_a_quota_and_nothing_is_missing_from_the_sum(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 1_000)),
        portfolio(MASTER, holding(PETROBRAS, 1_580), net_asset_value=2_000, hidden=21, hidden_until=FEBRUARY),
    )

    expanded = month.expand()

    assert lines(expanded.holdings) == [(asset_key.fund(MASTER), 100, 1_000)]
    assert (expanded.hidden_percentage, expanded.hidden_until) == (0, None)
    assert (expanded.unavailable_percentage, expanded.unavailable_until) == (21, FEBRUARY)


def test_the_date_is_the_one_of_the_last_part_to_open(month: Month) -> None:
    january, march = date(2027, 1, 29), date(2027, 3, 31)
    month.add(
        portfolio(FUND, quota(MASTER, 450), quota(CASH_FUND, 450), hidden=10, hidden_until=january),
        portfolio(MASTER, holding(PETROBRAS, 900), hidden=10, hidden_until=FEBRUARY),
        portfolio(CASH_FUND, holding(REPO, 500), hidden=50, hidden_until=march),
    )

    expanded = month.expand()

    # The cash fund hides too much to be opened: what it hides is not missing here.
    assert (expanded.hidden_percentage, expanded.hidden_until) == (Decimal("14.5"), FEBRUARY)
    assert (expanded.unavailable_percentage, expanded.unavailable_until) == (37, march)


def test_liabilities_subtract_and_derivatives_stay_out_of_the_sum(month: Month) -> None:
    short_vale = asset_key.to_short(VALE)
    month.add(
        portfolio(FUND, quota(MASTER, 500), holding(REPO, 500)),
        portfolio(MASTER, holding(PETROBRAS, 1_200), holding(short_vale, -200), derivative(GOLD_FUTURE, 4_000)),
    )

    expanded = month.expand()

    assert expanded.holdings == (
        Holding(PETROBRAS, HoldingKind.ASSET, None, Decimal(600), Decimal(60)),
        Holding(REPO, HoldingKind.ASSET, None, Decimal(500), Decimal(50)),
        Holding(short_vale, HoldingKind.LIABILITY, None, Decimal(-100), Decimal(-10)),
        Holding(GOLD_FUTURE, HoldingKind.DERIVATIVE, None, Decimal(2_000), None),
    )


def test_what_is_to_be_received_and_paid_is_one_line_of_cash(month: Month) -> None:
    # SMAL11 in October 2026: it sold a third of the portfolio, bought another, and neither was settled yet.
    month.add(
        portfolio(
            FUND,
            holding(VALE, 9_928),
            holding(asset_key.RECEIVABLE, 2_916),
            holding(asset_key.PAYABLE, -2_869),
            holding(asset_key.CASH, 26),
            holding(asset_key.OTHER_LIABILITY, -1),
            net_asset_value=10_000,
        )
    )

    assert lines(month.expand().holdings) == [(VALE, Decimal("99.28"), 9_928), (NET_CASH, Decimal("0.72"), 72)]


def test_cash_that_is_missing_is_a_liability(month: Month) -> None:
    month.add(portfolio(FUND, holding(VALE, 1_120), holding(asset_key.PAYABLE, -120)))

    assert month.expand().holdings[-1] == Holding(NET_CASH, HoldingKind.LIABILITY, None, Decimal(-120), Decimal(-12))


def test_the_adjustment_of_a_future_is_cash_and_the_future_has_no_weight(month: Month) -> None:
    # OURO11 follows gold with 4,472 contracts, and the file only has the 0.16 % that it lost on the last day.
    month.add(
        portfolio(
            FUND,
            holding(REPO, 10_016),
            holding(GOLD_FUTURE, -16, quantity=4_472),
            holding(asset_key.create("FUTURE", "GLDX26"), 5),
            net_asset_value=10_000,
        )
    )

    assert month.expand().holdings == (
        Holding(REPO, HoldingKind.ASSET, None, Decimal(10_016), Decimal("100.16")),
        Holding(NET_CASH, HoldingKind.LIABILITY, None, Decimal(-11), Decimal("-0.11")),
        Holding(GOLD_FUTURE, HoldingKind.DERIVATIVE, Decimal(4_472), Decimal(0), None),
    )


def test_the_futures_of_the_funds_inside_have_no_quantity(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 500), holding(REPO, 500), holding(GOLD_FUTURE, 0, quantity=10)),
        portfolio(MASTER, holding(REPO, 990), holding(GOLD_FUTURE, 10, quantity=7)),
    )

    assert month.expand().holdings[-1] == Holding(GOLD_FUTURE, HoldingKind.DERIVATIVE, None, Decimal(0), None)


def test_funds_that_invest_in_each_other_end_with_what_they_hold(month: Month) -> None:
    # Half of the 10 % that goes to the other fund comes back, and so on: 90 / 0.95 = 94.7368 % in the end.
    month.add(
        portfolio(FUND, quota(MASTER, 100), holding(VALE, 900)),
        portfolio(MASTER, quota(FUND, 500), holding(PETROBRAS, 500)),
    )

    assert lines(month.expand().holdings) == [
        (VALE, Decimal("94.736842"), Decimal("947.37")),
        (PETROBRAS, Decimal("5.263158"), Decimal("52.63")),
    ]


def test_stops_at_the_last_level_allowed(month: Month) -> None:
    month.add(
        portfolio(FUND, quota(MASTER, 1_000)),
        portfolio(MASTER, quota(CASH_FUND, 1_000)),
        portfolio(CASH_FUND, holding(REPO, 1_000)),
    )

    assert lines(month.expand(ExpansionLimits(max_depth=1)).holdings) == [(asset_key.fund(CASH_FUND), 100, 1_000)]
