from collections.abc import Sequence
from datetime import date

import pytest

from fund_capture.features.expand_portfolios.month_view import view_month
from fund_capture.features.expand_portfolios.presentation_selector import PresentationLimits, select_presentation
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import NET_CASH, REPO, AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Holding, HoldingKind, Presentation
from tests.support.portfolios import NOVEMBER, Number, decimal, derivative, holding, portfolio

FUND = Cnpj("10406511000161")
FLOATING_RATE_BOND = asset_key.bond("210100", date(2028, 9, 1))
INFLATION_BOND = asset_key.bond("760199", date(2035, 5, 15))
FOREIGN_ETF = asset_key.foreign("IVV")
DOLLAR_FUTURE = asset_key.create("FUTURE", "DOLF27")
NAMELESS_DEBENTURE = asset_key.create("DEBENTURE", "DEB")


def weigh(key: AssetKey, weight: Number) -> Holding:
    return holding(key, decimal(weight) * 10)._replace(weight=decimal(weight))


def open_future(key: AssetKey) -> Holding:
    return derivative(key, 0, quantity=5)


def guarantee(weight: Number) -> list[Holding]:
    """Floating rate bonds and repos, with the rest of the money in a foreign ETF."""
    half = decimal(weight) / 2
    return [weigh(FLOATING_RATE_BOND, half), weigh(REPO, half), weigh(FOREIGN_ETF, 100 - decimal(weight))]


def select(
    holdings: Sequence[Holding], *, is_etf: bool = True, declared: Sequence[Holding] | None = None
) -> Presentation:
    """Unless the test says otherwise, the fund itself holds the futures."""
    fund = portfolio(FUND, *(holdings if declared is None else declared), is_etf=is_etf)
    view = view_month(NOVEMBER, [fund], set(), {NAMELESS_DEBENTURE})
    return select_presentation(view.funds[FUND], holdings, view.unidentified_assets, PresentationLimits())


@pytest.mark.parametrize(
    ("is_etf", "weight", "expected"),
    [
        (True, 100, Presentation.FUTURES),
        (True, 15, Presentation.FUTURES),
        (True, 14.9, Presentation.HOLDINGS),
        (False, 80, Presentation.FUTURES),
        (False, 79.9, Presentation.HOLDINGS),
    ],
)
def test_futures_explain_the_fund_that_keeps_money_to_guarantee_them(
    is_etf: bool, weight: float, expected: Presentation
) -> None:
    bonds_and_repos = guarantee(weight)

    assert select([*bonds_and_repos, open_future(asset_key.to_short(DOLLAR_FUTURE))], is_etf=is_etf) is expected
    assert select(bonds_and_repos, is_etf=is_etf) is Presentation.HOLDINGS


@pytest.mark.parametrize(("is_etf", "expected"), [(True, Presentation.HOLDINGS), (False, Presentation.FUTURES)])
def test_the_futures_of_a_fund_inside_an_etf_do_not_explain_the_etf(is_etf: bool, expected: Presentation) -> None:
    # The cash fund of an ETF of treasury bonds has three futures. Many of the other funds keep everything in a master.
    assert select([*guarantee(100), open_future(DOLLAR_FUTURE)], is_etf=is_etf, declared=[]) is expected


def test_a_future_that_the_etf_closed_during_the_month_does_not_explain_it() -> None:
    closed = holding(DOLLAR_FUTURE, 100)

    assert closed.kind is HoldingKind.ASSET
    assert select([*guarantee(100), open_future(DOLLAR_FUTURE)], declared=[closed]) is Presentation.HOLDINGS


def test_a_bond_that_the_fund_buys_for_its_return_is_not_a_guarantee() -> None:
    assert select([weigh(INFLATION_BOND, 100), open_future(DOLLAR_FUTURE)]) is Presentation.SINGLE_ASSET


def test_what_the_fund_has_to_receive_for_shares_that_it_sold_is_not_a_guarantee() -> None:
    holdings = [weigh(FOREIGN_ETF, 65), weigh(NET_CASH, 35), open_future(DOLLAR_FUTURE)]

    assert select(holdings) is Presentation.HOLDINGS


@pytest.mark.parametrize(("weight", "expected"), [(90, Presentation.SINGLE_ASSET), (89.9, Presentation.HOLDINGS)])
def test_one_asset_explains_the_fund_that_puts_almost_everything_in_it(weight: float, expected: Presentation) -> None:
    assert select([weigh(FOREIGN_ETF, weight), weigh(NET_CASH, 100 - decimal(weight))]) is expected


@pytest.mark.parametrize(
    ("weight", "expected"),
    [(95, Presentation.UNIDENTIFIED), (20.1, Presentation.UNIDENTIFIED), (20, Presentation.HOLDINGS)],
)
def test_nothing_explains_the_fund_whose_assets_the_file_does_not_identify(
    weight: float, expected: Presentation
) -> None:
    assert select([weigh(NAMELESS_DEBENTURE, weight), weigh(INFLATION_BOND, 100 - decimal(weight))]) is expected


def test_assets_that_the_file_does_not_identify_come_before_the_futures() -> None:
    holdings = [weigh(NAMELESS_DEBENTURE, 50), weigh(REPO, 50), open_future(DOLLAR_FUTURE)]

    assert select(holdings) is Presentation.UNIDENTIFIED
