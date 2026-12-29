"""Turns positions into weights and checks that they explain the net asset value."""

from collections import defaultdict
from collections.abc import Callable, Iterable, Mapping, Sequence
from dataclasses import dataclass
from decimal import Decimal
from typing import NamedTuple

from fund_capture.features.import_portfolios.application import FUTURES, SWAPS, Application, signed
from fund_capture.features.import_portfolios.cda_reader import CdaMonth
from fund_capture.features.import_portfolios.records import DeclaredPortfolio, Position
from fund_capture.features.import_portfolios.share_prices import SharePrices
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.cvm_files import InvalidFileError
from fund_capture.shared.model import Holding, HoldingKind, Portfolio, in_screen_order
from fund_capture.shared.numbers import round_half_up

_WEIGHT_DIGITS = 6
_MIN_PORTFOLIOS_TO_JUDGE_THE_FILE = 20
_ZERO = Decimal(0)

#: A net asset value of a few cents makes percentages that no column can hold, always in rejected portfolios.
_MAX_PERCENTAGE = Decimal(10) ** 9


@dataclass(frozen=True, slots=True)
class Limits:
    """Limits of the checks, as fractions: 0.05 is 5 %."""

    #: A portfolio whose weights miss 100 % by more than this is not released.
    max_undetailed: Decimal = Decimal("0.05")

    #: A portfolio with more than this of its net asset value in shares at prices that are not the ones of the month is
    #: not released: the manager delivered the portfolio of another month.
    max_mispriced: Decimal = Decimal("0.5")

    #: A quantity is dropped when its price is further than this from the price of the other funds.
    max_price_difference: Decimal = Decimal("0.005")


class _SumRule(NamedTuple):
    includes_futures: bool
    includes_swaps: bool

    def includes(self, application: Application) -> bool:
        if application in FUTURES:
            return self.includes_futures
        return self.includes_swaps or application not in SWAPS


#: Ways of treating futures and swaps, from the simplest: when two close equally well, the first wins.
_SUM_RULES = (_SumRule(False, False), _SumRule(True, False), _SumRule(False, True), _SumRule(True, True))


def check_month(month: CdaMonth, last_net_asset_values: Mapping[Cnpj, Decimal], limits: Limits) -> list[Portfolio]:
    """Checks every portfolio of the month.

    ``last_net_asset_values`` has the net asset value of each fund in its last portfolio before this month. Raises
    InvalidFileError when most portfolios fail: one in twenty always does, but when most of them do, it is the file that
    changed.
    """
    portfolios = [
        check_portfolio(declared, month.share_prices, last_net_asset_values.get(declared.fund.cnpj), limits)
        for declared in month.portfolios
    ]
    rejected = sum(portfolio.rejection_reason is not None for portfolio in portfolios)
    if len(portfolios) >= _MIN_PORTFOLIOS_TO_JUDGE_THE_FILE and rejected > len(portfolios) // 2:
        raise InvalidFileError(f"{rejected} of the {len(portfolios)} portfolios fail the checks.")
    return portfolios


def check_portfolio(
    declared: DeclaredPortfolio, prices: SharePrices, last_net_asset_value: Decimal | None, limits: Limits
) -> Portfolio:
    fund = declared.fund
    net_asset_value = fund.net_asset_value

    def percentage(value: Decimal) -> Decimal:
        share = round(value / net_asset_value * 100, _WEIGHT_DIGITS)
        return max(-_MAX_PERCENTAGE, min(_MAX_PERCENTAGE, share))

    def build(
        hidden: Decimal,
        gross_hidden: Decimal,
        undetailed: Decimal,
        defect: str | None,
        holdings: Iterable[Holding] = (),
    ) -> Portfolio:
        return Portfolio(
            cnpj=fund.cnpj,
            reference_date=declared.reference_date,
            fund_name=fund.name,
            is_etf=fund.is_etf,
            net_asset_value=net_asset_value,
            hidden_percentage=hidden,
            gross_hidden_percentage=gross_hidden,
            hidden_until=max((line.hidden_until for line in declared.hidden_lines if line.hidden_until), default=None),
            undetailed_percentage=undetailed,
            rejection_reason=defect,
            holdings=in_screen_order(holdings),
        )

    if net_asset_value <= 0:
        return build(_ZERO, _ZERO, _ZERO, "The net asset value is not positive.")

    rule = _choose_sum_rule(declared)
    hidden = percentage(_hidden_total(declared, rule))
    gross_hidden = percentage(sum((abs(line.market_value) for line in declared.hidden_lines), _ZERO))
    difference = _total(declared, rule) / net_asset_value - 1
    if defect := _find_defect(declared, prices, last_net_asset_value, difference, limits):
        return build(hidden, gross_hidden, percentage(-difference * net_asset_value), defect)

    holdings = _group(declared.positions, rule, prices, percentage)
    undetailed = 100 - sum((holding.weight or _ZERO for holding in holdings), _ZERO) - hidden
    return build(hidden, gross_hidden, undetailed, None, holdings)


def _group(
    positions: Sequence[Position], rule: _SumRule, prices: SharePrices, percentage: Callable[[Decimal], Decimal]
) -> list[Holding]:
    """One line for each asset."""
    groups: defaultdict[tuple[AssetKey, bool], list[Position]] = defaultdict(list)
    for position in positions:
        groups[position.asset.key, rule.includes(position.application)].append(position)

    holdings = []
    for (key, is_included), group in groups.items():
        value = sum((position.value for position in group), _ZERO)
        if not value:
            continue
        quantity_is_known = all(position.quantity is not None and prices.confirms(position) for position in group)
        kind = HoldingKind.LIABILITY if value < 0 else HoldingKind.ASSET
        holdings.append(
            Holding(
                key,
                kind if is_included else HoldingKind.DERIVATIVE,
                sum((position.quantity or _ZERO for position in group), _ZERO) if quantity_is_known else None,
                value,
                percentage(value) if is_included else None,
            )
        )
    return holdings


def _find_defect(
    declared: DeclaredPortfolio,
    prices: SharePrices,
    last_net_asset_value: Decimal | None,
    difference: Decimal,
    limits: Limits,
) -> str | None:
    """Why the portfolio cannot be released, or None."""
    net_asset_value = declared.fund.net_asset_value
    if net_asset_value == last_net_asset_value:
        # Fees alone change it every day: in 22,718 pairs of months, only what the manager forgot to update repeats it.
        return "The net asset value is that of the last portfolio, to the cent."
    if abs(difference) > limits.max_undetailed:
        return f"The weights add up to {_two_digits((difference + 1) * 100)} % of the net asset value."
    refuted = sum((abs(position.value) for position in declared.positions if prices.refutes(position)), _ZERO)
    if refuted / net_asset_value > limits.max_mispriced:
        share = _two_digits(refuted / net_asset_value * 100)
        return f"{share} % of the net asset value is in shares whose price differs from the other funds."
    return None


def _choose_sum_rule(declared: DeclaredPortfolio) -> _SumRule:
    """Whether futures and swaps are part of the sum.

    Some managers declare the day's adjustment of a future or swap, others the value of the contract. The adjustment is
    part of the net asset value and the contract is not, so what closes the sum tells them apart.
    """
    net_asset_value = declared.fund.net_asset_value
    return min(_SUM_RULES, key=lambda rule: round(abs(_total(declared, rule) / net_asset_value - 1), 5))


def _total(declared: DeclaredPortfolio, rule: _SumRule) -> Decimal:
    visible = (position.value for position in declared.positions if rule.includes(position.application))
    return sum(visible, _ZERO) + _hidden_total(declared, rule)


def _hidden_total(declared: DeclaredPortfolio, rule: _SumRule) -> Decimal:
    lines = (line for line in declared.hidden_lines if rule.includes(line.application))
    return sum((signed(line.application, line.market_value) for line in lines), _ZERO)


def _two_digits(value: Decimal) -> str:
    """Zero has no sign: -0.001 is "0.00"."""
    return f"{round_half_up(value, 2) + 0:.2f}"
