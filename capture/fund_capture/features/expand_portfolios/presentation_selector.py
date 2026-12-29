"""Tells the funds that a list of assets explains from those that it does not.

An ETF that follows gold through futures only has treasury bonds and repos, and its list says nothing about gold. One
that follows bitcoin with coins and futures seems to have 40 % in treasury bonds. And some managers send a list without
the names.
"""

from collections.abc import Sequence, Set
from dataclasses import dataclass
from decimal import Decimal

from fund_capture.features.expand_portfolios.month_view import Fund
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import Holding, Presentation

#: The bond that pays the interest rate of each day: LFT, or Tesouro Selic.
_FLOATING_RATE_BOND = asset_key.bond("210100", None)
_ZERO = Decimal(0)


@dataclass(frozen=True, slots=True)
class PresentationLimits:
    """Fractions of the net asset value."""

    #: An ETF with futures and at least this much in floating rate bonds and repos follows part of its index with the
    #: futures: the money is there to guarantee them. Below are the ETFs that only invest their spare cash, up to 4 %.
    min_etf_guarantee: Decimal = Decimal("0.15")

    #: The same for the other funds, which also buy these bonds for their return.
    min_fund_guarantee: Decimal = Decimal("0.80")

    #: With at least this much in one asset, the fund is explained by it.
    min_single_asset: Decimal = Decimal("0.90")

    #: With more than this in assets that the file does not identify, nothing explains the fund.
    max_unidentified: Decimal = Decimal("0.20")


def select_presentation(
    fund: Fund, holdings: Sequence[Holding], unidentified_assets: Set[AssetKey], limits: PresentationLimits
) -> Presentation:
    """``fund`` is the portfolio as the manager declared it, and ``holdings`` what it has once the funds are opened."""
    weights = [(holding.asset_key, holding.weight or _ZERO) for holding in holdings]
    if sum((weight for key, weight in weights if key in unidentified_assets), _ZERO) > limits.max_unidentified * 100:
        return Presentation.UNIDENTIFIED

    guarantee = sum((weight for key, weight in weights if _is_guarantee(key)), _ZERO)
    min_guarantee = limits.min_etf_guarantee if fund.is_etf else limits.min_fund_guarantee
    if guarantee >= min_guarantee * 100 and _uses_futures(fund, holdings):
        return Presentation.FUTURES

    largest = max((weight for _, weight in weights), default=_ZERO)
    return Presentation.SINGLE_ASSET if largest >= limits.min_single_asset * 100 else Presentation.HOLDINGS


def _uses_futures(fund: Fund, holdings: Sequence[Holding]) -> bool:
    """An ETF follows its index with futures of its own.

    The fund where it leaves its spare cash may have others, and they say nothing about the ETF. The other funds often
    keep everything in a master.
    """
    if fund.is_etf:
        return any(position.is_open_future for position in fund.positions)
    return any(asset_key.is_future(holding.asset_key) for holding in holdings)


def _is_guarantee(key: AssetKey) -> bool:
    return key == asset_key.REPO or key.startswith(_FLOATING_RATE_BOND)
