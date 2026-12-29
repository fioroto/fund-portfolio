from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.cda_reader import CdaMonth
from fund_capture.features.import_portfolios.portfolio_checker import Limits, check_month, check_portfolio
from fund_capture.features.import_portfolios.records import DeclaredPortfolio, HiddenLine, Position
from fund_capture.features.import_portfolios.share_prices import SharePrices
from fund_capture.shared.cvm_files import InvalidFileError
from fund_capture.shared.model import Delivery, HoldingKind, Portfolio
from tests.support.cda_lines import HOLDER, classify, line

MONTH = date(2026, 11, 30)
LIMITS = Limits()
Number = Decimal | float


@pytest.fixture
def prices() -> SharePrices:
    return SharePrices(LIMITS.max_price_difference)


def share(
    ticker: str, value: Number, quantity: Number | None = None, security_type: str = "Ação ordinária"
) -> Position:
    return classify(
        line(
            Application.SHARE,
            quantity=value if quantity is None else quantity,
            market_value=value,
            security_type=security_type,
            code=ticker,
        )
    )


def contract(application: Application, value: Number) -> Position:
    return classify(line(application, quantity=None, market_value=value, code="WDOFF27"))


def declare(net_asset_value: Number, *positions: Position) -> DeclaredPortfolio:
    fund = Delivery(HOLDER, "FUND", Decimal(str(net_asset_value)), is_etf=False)
    return DeclaredPortfolio(fund, MONTH, list(positions))


def check(net_asset_value: Number, *positions: Position, prices: SharePrices | None = None) -> Portfolio:
    prices = prices or SharePrices(LIMITS.max_price_difference)
    return check_portfolio(declare(net_asset_value, *positions), prices, None, LIMITS)


def test_own_and_lent_shares_are_one_holding_and_liabilities_subtract() -> None:
    payable = contract(Application.PAYABLE, 20)

    portfolio = check(1000, share("PETR3", 184), share("PETR3", 270), share("VALE3", 566), payable)

    assert portfolio.rejection_reason is None
    assert [(holding.asset_key, holding.kind, holding.weight) for holding in portfolio.holdings] == [
        ("EQUITY|VALE3", HoldingKind.ASSET, Decimal("56.6")),
        ("EQUITY|PETR3", HoldingKind.ASSET, Decimal("45.4")),
        ("PAYABLE", HoldingKind.LIABILITY, -2),
    ]
    assert portfolio.holdings[1].quantity == 454
    assert portfolio.undetailed_percentage == 0


def test_a_future_counts_when_the_portfolio_only_closes_with_it() -> None:
    portfolio = check(1000, share("VALE3", 980), contract(Application.BOUGHT_FUTURE, 20))

    future = portfolio.holdings[-1]
    assert (future.asset_key, future.kind, future.weight) == ("FUTURE|WDOF27", HoldingKind.ASSET, 2)
    assert portfolio.undetailed_percentage == 0


def test_a_future_declared_by_the_value_of_the_contract_stays_out_of_the_sum() -> None:
    portfolio = check(1000, share("VALE3", 1000), contract(Application.SOLD_FUTURE, 5000))

    future = portfolio.holdings[-1]
    assert (future.asset_key, future.kind, future.weight) == ("SHORT|FUTURE|WDOF27", HoldingKind.DERIVATIVE, None)
    assert (portfolio.holdings[0].weight, portfolio.undetailed_percentage) == (100, 0)


def test_futures_and_swaps_are_decided_apart() -> None:
    portfolio = check(
        1000,
        share("VALE3", 1030),
        contract(Application.BOUGHT_FUTURE, 7000),
        contract(Application.SWAP_PAYABLE, 30),
    )

    with_weight = [holding.asset_key for holding in portfolio.holdings if holding.weight is not None]
    assert with_weight == ["EQUITY|VALE3", "SWAP|WDOFF27"]


@pytest.mark.parametrize(
    ("total", "undetailed", "reason"),
    [
        ("1000", "0", None),
        ("960", "4", None),
        ("1040", "-4", None),
        ("940", "6", "The weights add up to 94.00 % of the net asset value."),
        ("1288.7", "-28.87", "The weights add up to 128.87 % of the net asset value."),
    ],
)
def test_a_portfolio_that_misses_more_than_the_limit_is_rejected(
    total: str, undetailed: str, reason: str | None
) -> None:
    portfolio = check(1000, share("VALE3", Decimal(total)))

    assert (portfolio.undetailed_percentage, portfolio.rejection_reason) == (Decimal(undetailed), reason)
    assert bool(portfolio.holdings) == (reason is None)


@pytest.mark.parametrize(
    ("last_net_asset_value", "reason"),
    [
        (Decimal(1000), "The net asset value is that of the last portfolio, to the cent."),
        (Decimal("999.99"), None),
        (None, None),
    ],
)
def test_the_last_portfolio_delivered_again_is_rejected(
    prices: SharePrices, last_net_asset_value: Decimal | None, reason: str | None
) -> None:
    portfolio = check_portfolio(declare(1000, share("VALE3", 1000)), prices, last_net_asset_value, LIMITS)

    assert portfolio.rejection_reason == reason
    assert bool(portfolio.holdings) == (reason is None)


def test_a_fund_without_net_asset_value_is_rejected() -> None:
    assert check(0, share("VALE3", 10)).rejection_reason == "The net asset value is not positive."


def test_what_is_hidden_is_part_of_the_sum_with_the_sign_of_its_group(prices: SharePrices) -> None:
    declared = declare(1000, share("VALE3", 700))
    declared.hidden_lines += [
        HiddenLine(HOLDER, Application.SHARE, Decimal(350), date(2027, 1, 31)),
        HiddenLine(HOLDER, Application.WRITTEN_OPTION, Decimal(50), date(2027, 2, 28)),
    ]

    portfolio = check_portfolio(declared, prices, None, LIMITS)

    assert portfolio.rejection_reason is None
    assert (portfolio.hidden_percentage, portfolio.gross_hidden_percentage) == (30, 40)
    assert (portfolio.undetailed_percentage, portfolio.hidden_until) == (0, date(2027, 2, 28))


def test_a_quantity_that_disagrees_with_the_price_of_the_other_funds_is_dropped(prices: SharePrices) -> None:
    for value in (5760, 5761, 5762):
        prices.observe(share("VALE3", value, quantity=100))
    itau = share("ITSA4", 423.8, quantity=5)

    right = check(1000, share("VALE3", 576.2, quantity=10), itau, prices=prices)
    wrong = check(1000, share("VALE3", 576.2, quantity=1000), itau, prices=prices)

    assert [holding.quantity for holding in right.holdings] == [10, 5]
    assert [holding.quantity for holding in wrong.holdings] == [None, 5]
    assert [holding.weight for holding in right.holdings] == [holding.weight for holding in wrong.holdings]


@pytest.mark.parametrize(("funds", "percentage", "is_rejected"), [(10, 49, False), (10, 51, True), (9, 100, False)])
def test_the_portfolio_of_another_month_is_rejected(
    prices: SharePrices, funds: int, percentage: int, is_rejected: bool
) -> None:
    # The manager delivered August with the prices of July: VALE3 at 76.28, when every other fund has it at 77.85.
    july, august = Decimal("76.28"), Decimal("77.85")
    for quantity in range(1, funds + 1):
        prices.observe(share("VALE3", august * quantity, quantity=quantity))

    portfolio = check(
        100 * july,
        share("VALE3", percentage * july, quantity=percentage),
        share("ITSA4", (100 - percentage) * july),
        prices=prices,
    )

    reason = "51.00 % of the net asset value is in shares whose price differs from the other funds."
    assert portfolio.rejection_reason == (reason if is_rejected else None)
    assert bool(portfolio.holdings) == (not is_rejected)


@pytest.mark.parametrize(
    ("code", "security_type"), [("NVDC34", "BDR não patrocinado"), ("ONCO11", "Bônus de subscrição")]
)
def test_each_manager_makes_its_own_price_for_what_trades_little(
    prices: SharePrices, code: str, security_type: str
) -> None:
    for quantity in range(1, 11):
        prices.observe(share(code, 20 * quantity, quantity=quantity, security_type=security_type))

    portfolio = check(1000, share(code, 1000, quantity=40, security_type=security_type), prices=prices)

    assert portfolio.rejection_reason is None
    assert [holding.quantity for holding in portfolio.holdings] == [None]


@pytest.mark.parametrize(("portfolios", "failures", "is_refused"), [(20, 10, False), (20, 11, True), (19, 19, False)])
def test_when_most_portfolios_fail_it_is_the_file_that_changed(
    prices: SharePrices, portfolios: int, failures: int, is_refused: bool
) -> None:
    declared = [declare(1000 if index < failures else 100, share("ITSA4", 100)) for index in range(portfolios)]
    month = CdaMonth(MONTH, declared, [], prices)

    if is_refused:
        with pytest.raises(InvalidFileError, match="11 of the 20 portfolios fail the checks"):
            check_month(month, {}, LIMITS)
    else:
        rejected = [portfolio for portfolio in check_month(month, {}, LIMITS) if portfolio.rejection_reason]
        assert len(rejected) == failures
