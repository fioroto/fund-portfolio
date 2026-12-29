from collections.abc import Mapping
from datetime import date
from decimal import Decimal

from fund_capture.features.expand_portfolios.handler import expand_portfolios
from fund_capture.features.expand_portfolios.look_through import ExpansionLimits
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    AssetType,
    Deliveries,
    Delivery,
    ExpandedPortfolio,
    ImportedMonth,
    ListedFund,
    NamedAsset,
    Portfolio,
    Presentation,
)
from tests.support.portfolios import holding, portfolio, quota

SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)
FUND = Cnpj("13143665000104")
MASTER = Cnpj("20485420000112")
PETROBRAS = asset_key.equity("PETR4")


def deliver(*funds: Cnpj, is_etf: bool = False) -> dict[Cnpj, Delivery]:
    return {cnpj: Delivery(cnpj, "FUND", Decimal(1000), is_etf) for cnpj in funds}


def expand(
    *portfolios: Portfolio, deliveries: Deliveries | None = None, assets: Mapping[AssetKey, NamedAsset] | None = None
) -> list[ExpandedPortfolio]:
    month = ImportedMonth(NOVEMBER, portfolios, [])
    return expand_portfolios([month], deliveries or {}, assets or {}, [ListedFund(FUND)], ExpansionLimits())


def test_opens_the_funds_of_the_list_and_not_the_ones_inside_them() -> None:
    (expanded,) = expand(portfolio(FUND, quota(MASTER, 1000)), portfolio(MASTER, holding(PETROBRAS, 1000)))

    assert (expanded.cnpj, expanded.reference_date) == (FUND, NOVEMBER)
    assert [item.asset_key for item in expanded.holdings] == [PETROBRAS]


def test_leaves_out_the_portfolio_that_was_rejected() -> None:
    assert expand(portfolio(FUND, rejection_reason="The net asset value is not positive.")) == []


def test_a_fund_that_delivered_in_the_two_months_before_is_late() -> None:
    feeder = portfolio(FUND, quota(MASTER, 700), holding(PETROBRAS, 300))

    def unavailable(deliveries: Deliveries) -> Decimal:
        return expand(feeder, deliveries=deliveries)[0].unavailable_percentage

    both = deliver(FUND, MASTER)
    assert unavailable({SEPTEMBER: both, OCTOBER: both, NOVEMBER: deliver(FUND)}) == 70
    assert unavailable({SEPTEMBER: both, OCTOBER: both, NOVEMBER: both}) == 0

    # FIPs and FIDCs deliver once per quarter.
    assert unavailable({SEPTEMBER: deliver(FUND), OCTOBER: both, NOVEMBER: deliver(FUND)}) == 0
    assert unavailable({OCTOBER: both, NOVEMBER: deliver(FUND)}) == 0


def test_an_etf_is_never_late_inside_a_fund() -> None:
    before = {**deliver(FUND), **deliver(MASTER, is_etf=True)}
    deliveries = {SEPTEMBER: before, OCTOBER: before, NOVEMBER: deliver(FUND)}

    (expanded,) = expand(portfolio(FUND, quota(MASTER, 1000)), deliveries=deliveries)

    assert expanded.unavailable_percentage == 0


def test_an_asset_without_a_name_explains_nothing() -> None:
    nameless = NamedAsset(PETROBRAS, AssetType.OTHER, "Não identificado", is_identified=False)

    (expanded,) = expand(portfolio(FUND, holding(PETROBRAS, 1000)), assets={PETROBRAS: nameless})

    assert expanded.presentation is Presentation.UNIDENTIFIED
