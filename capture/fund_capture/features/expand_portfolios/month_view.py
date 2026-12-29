"""Everything known about a month, ready to open the funds inside the portfolios."""

from collections.abc import Iterable, Mapping, Set
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from typing import NamedTuple

from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import HoldingKind, Portfolio

#: What is only money on its way in or out.
_CASH = frozenset({asset_key.CASH, asset_key.RECEIVABLE, asset_key.PAYABLE, asset_key.OTHER_LIABILITY})


class Position(NamedTuple):
    """A holding with what matters to open it."""

    #: All the kinds of cash have the same key here.
    asset_key: AssetKey
    kind: HoldingKind
    quantity: Decimal | None
    market_value: Decimal

    #: The fund behind the quota, or None when the holding is something else.
    held_fund: Cnpj | None

    #: A future or something about it, such as the adjustment of the day.
    is_future: bool

    @property
    def is_open_future(self) -> bool:
        """A future in the sum without quantity was closed during the month: only the adjustment of the day is left."""
        return self.is_future and (self.kind is HoldingKind.DERIVATIVE or self.quantity is not None)


@dataclass(frozen=True, slots=True)
class Fund:
    """The portfolio of a fund in the month, as the manager declared it. The percentages go from 0 to 100."""

    cnpj: Cnpj
    is_etf: bool
    net_asset_value: Decimal
    hidden_percentage: Decimal
    gross_hidden_percentage: Decimal
    hidden_until: date | None
    positions: tuple[Position, ...]


@dataclass(frozen=True, slots=True)
class MonthView:
    reference_date: date

    #: The funds of the list and the funds inside them, without the portfolios that were rejected.
    funds: Mapping[Cnpj, Fund]

    #: Funds that delivered in the two months before and not in this one yet. A single month says little: FIPs and FIDCs
    #: deliver once per quarter.
    late_funds: Set[Cnpj]

    #: Assets of which the files say neither the name nor the issuer.
    unidentified_assets: Set[AssetKey]


def view_month(
    reference_date: date,
    portfolios: Iterable[Portfolio],
    late_funds: Set[Cnpj],
    unidentified_assets: Set[AssetKey],
) -> MonthView:
    funds = {
        portfolio.cnpj: Fund(
            portfolio.cnpj,
            portfolio.is_etf,
            portfolio.net_asset_value,
            portfolio.hidden_percentage,
            portfolio.gross_hidden_percentage,
            portfolio.hidden_until,
            tuple(
                Position(
                    asset_key.NET_CASH if key in _CASH else key,
                    kind,
                    quantity,
                    market_value,
                    asset_key.held_fund(key) if kind is HoldingKind.ASSET else None,
                    asset_key.is_future(key),
                )
                for key, kind, quantity, market_value, _ in portfolio.holdings
            ),
        )
        for portfolio in portfolios
        if portfolio.rejection_reason is None
    }
    return MonthView(reference_date, funds, late_funds, unidentified_assets)
