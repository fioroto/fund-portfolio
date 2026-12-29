"""Replaces each quota by the assets of its fund, in proportion to how much of the fund the portfolio owns.

An ETF stays as a quota, and so does a fund without a good portfolio in the month or that hides too much. What is only
money on its way in or out becomes a single line of cash.
"""

from collections import defaultdict
from dataclasses import dataclass, field
from datetime import date
from decimal import Decimal

from fund_capture.features.expand_portfolios.month_view import Fund, MonthView, Position
from fund_capture.features.expand_portfolios.presentation_selector import PresentationLimits, select_presentation
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import ExpandedPortfolio, Holding, HoldingKind, in_screen_order

_WEIGHT_DIGITS = 6
_VALUE_DIGITS = 2
_ZERO = Decimal(0)


@dataclass(frozen=True, slots=True)
class ExpansionLimits:
    #: A fund that hides more than this, as a fraction of its assets, stays as a quota.
    max_hidden: Decimal = Decimal("0.20")

    #: How many funds inside funds are opened in a row. Far above what exists, it only stops funds that invest in each
    #: other.
    max_depth: int = 20
    presentation: PresentationLimits = field(default_factory=PresentationLimits)


def expand(cnpj: Cnpj, month: MonthView, limits: ExpansionLimits) -> ExpandedPortfolio:
    expansion = _Expansion(month.funds[cnpj], month, limits)
    expansion.open_all_levels()
    return expansion.finish()


class _Line:
    """What the portfolio has in an asset so far."""

    __slots__ = ("quantity", "value")

    def __init__(self, value: Decimal, quantity: Decimal | None) -> None:
        self.value = value
        self.quantity = quantity


class _Expansion:
    def __init__(self, fund: Fund, month: MonthView, limits: ExpansionLimits) -> None:
        self._fund = fund
        self._month = month
        self._limits = limits
        self._lines: dict[tuple[AssetKey, bool], _Line] = {}
        self._hidden = _ZERO
        self._unavailable = _ZERO
        self._hidden_until: date | None = None

    def open_all_levels(self) -> None:
        """The portfolio, then the funds inside it, then the funds inside those.

        A fund reached by several paths is opened once per level, and funds that invest in each other fade away until
        the last level. The stake is the fraction of each fund that belongs to the portfolio.
        """
        stakes = {self._fund.cnpj: Decimal(1)}
        depth = 0
        while stakes:
            inner_stakes: defaultdict[Cnpj, Decimal] = defaultdict(Decimal)
            for cnpj, stake in stakes.items():
                fund = self._month.funds[cnpj]
                self._hidden += stake * fund.net_asset_value * fund.hidden_percentage / 100
                self._add_unavailable(
                    stake * fund.net_asset_value * fund.gross_hidden_percentage / 100, fund.hidden_until
                )
                for position in fund.positions:
                    value = stake * position.market_value
                    inner = self._find_fund(position.held_fund)
                    if inner and depth < self._limits.max_depth and self._can_be_opened(inner):
                        inner_stakes[inner.cnpj] += value / inner.net_asset_value
                    else:
                        self._keep(position, value, inner, is_direct=depth == 0)
            stakes = inner_stakes
            depth += 1

    def finish(self) -> ExpandedPortfolio:
        lines = (
            self._to_holding(key, is_derivative, line.value, line.quantity)
            for (key, is_derivative), line in self._lines.items()
        )
        holdings = in_screen_order(line for line in lines if line.market_value or line.kind is HoldingKind.DERIVATIVE)
        hidden = self._percentage(self._hidden)
        return ExpandedPortfolio(
            cnpj=self._fund.cnpj,
            reference_date=self._month.reference_date,
            hidden_percentage=hidden,
            hidden_until=self._hidden_until,
            undetailed_percentage=100 - sum((holding.weight or _ZERO for holding in holdings), _ZERO) - hidden,
            unavailable_percentage=self._percentage(self._unavailable),
            presentation=select_presentation(
                self._fund, holdings, self._month.unidentified_assets, self._limits.presentation
            ),
            holdings=holdings,
        )

    def _find_fund(self, cnpj: Cnpj | None) -> Fund | None:
        return self._month.funds.get(cnpj) if cnpj else None

    def _can_be_opened(self, fund: Fund) -> bool:
        return not fund.is_etf and fund.gross_hidden_percentage <= self._limits.max_hidden * 100

    def _keep(self, position: Position, value: Decimal, held_fund: Fund | None, *, is_direct: bool) -> None:
        quantity = position.quantity if is_direct else None
        if position.kind is HoldingKind.DERIVATIVE:
            self._add(position.asset_key, True, value, quantity)
        elif position.is_future:
            # What enters the sum is the adjustment of the day, paid in cash on the next one. Its weight would pass for
            # the size of the position.
            self._add(asset_key.NET_CASH, False, value, None)
            if position.is_open_future:
                self._add(position.asset_key, True, _ZERO, quantity)
        else:
            self._add(position.asset_key, False, value, quantity)

        if held_fund:
            if not held_fund.is_etf:
                self._add_unavailable(value * held_fund.gross_hidden_percentage / 100, held_fund.hidden_until)
        elif position.held_fund in self._month.late_funds:
            self._add_unavailable(value, None)

    def _add(self, key: AssetKey, is_derivative: bool, value: Decimal, quantity: Decimal | None) -> None:
        """The quantity is only known when every part of it is."""
        line = self._lines.get((key, is_derivative))
        if line is None:
            self._lines[key, is_derivative] = _Line(value, quantity)
            return
        line.value += value
        line.quantity = None if line.quantity is None or quantity is None else line.quantity + quantity

    def _add_unavailable(self, value: Decimal, hidden_until: date | None) -> None:
        self._unavailable += value
        if hidden_until and (self._hidden_until is None or hidden_until > self._hidden_until):
            self._hidden_until = hidden_until

    def _to_holding(self, key: AssetKey, is_derivative: bool, value: Decimal, quantity: Decimal | None) -> Holding:
        kind = HoldingKind.LIABILITY if value < 0 else HoldingKind.ASSET
        return Holding(
            key,
            HoldingKind.DERIVATIVE if is_derivative else kind,
            quantity,
            round(value, _VALUE_DIGITS),
            None if is_derivative else self._percentage(value),
        )

    def _percentage(self, value: Decimal) -> Decimal:
        return round(value / self._fund.net_asset_value * 100, _WEIGHT_DIGITS)
