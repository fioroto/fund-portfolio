"""Portfolios with only what each test cares about."""

from collections.abc import Sequence
from datetime import date
from decimal import Decimal

from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Holding, HoldingKind, Portfolio

NOVEMBER = date(2026, 11, 30)
Number = Decimal | float


def decimal(number: Number) -> Decimal:
    return Decimal(str(number))


def holding(key: AssetKey, market_value: Number, quantity: Number | None = None) -> Holding:
    """The weight is left out, because nothing that comes after the checks reads it."""
    return Holding(
        key,
        HoldingKind.LIABILITY if market_value < 0 else HoldingKind.ASSET,
        None if quantity is None else decimal(quantity),
        decimal(market_value),
        None,
    )


def derivative(key: AssetKey, market_value: Number, quantity: Number | None = None) -> Holding:
    """A future or swap declared by the value of the contract."""
    return holding(key, market_value, quantity)._replace(kind=HoldingKind.DERIVATIVE)


def quota(fund: Cnpj, market_value: Number) -> Holding:
    return holding(asset_key.fund(fund), market_value)


def portfolio(
    cnpj: Cnpj,
    *holdings: Holding,
    month: date = NOVEMBER,
    net_asset_value: Number = 1000,
    is_etf: bool = False,
    hidden: Number = 0,
    gross_hidden: Number | None = None,
    hidden_until: date | None = None,
    rejection_reason: str | None = None,
    name: str = "FUND",
) -> Portfolio:
    return Portfolio(
        cnpj=cnpj,
        reference_date=month,
        fund_name=name,
        is_etf=is_etf,
        net_asset_value=decimal(net_asset_value),
        hidden_percentage=decimal(hidden),
        gross_hidden_percentage=decimal(hidden if gross_hidden is None else gross_hidden),
        hidden_until=hidden_until,
        undetailed_percentage=Decimal(0),
        rejection_reason=rejection_reason,
        holdings=holdings,
    )


def lines(holdings: Sequence[Holding]) -> list[tuple[AssetKey, Decimal | None, Decimal]]:
    return [(item.asset_key, item.weight, item.market_value) for item in holdings]
