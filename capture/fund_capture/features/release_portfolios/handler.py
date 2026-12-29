"""Decides which portfolios are released, and why the others are not.

The latest file of CVM decides for each month: what the manager hid or broke after a good delivery is no longer there,
and has to leave the screen.
"""

from collections.abc import Collection, Iterable, Iterator, Sequence
from dataclasses import dataclass
from datetime import date
from decimal import Decimal

from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    BlockedPortfolio,
    BlockReason,
    Deliveries,
    Delivery,
    ExpandedPortfolio,
    ImportedMonth,
    ListedFund,
    Portfolio,
    PortfolioRecord,
    ReleasedPortfolio,
)
from fund_capture.shared.months import end_of_month


@dataclass(frozen=True, slots=True)
class ReleaseLimits:
    #: A portfolio is not released when more than this fraction of it cannot be seen.
    max_unavailable: Decimal = Decimal("0.20")

    #: How many months the portfolio of an ETF stays on the screen after its own. Some managers hide each portfolio for
    #: 90 days, so the next one opens about four months after it, and CVM takes up to a week to remake the file. With
    #: four months here, the ETF would leave the screen in between.
    max_etf_age_in_months: int = 5

    #: The same for the other funds, whose managers may hide the portfolio for 180 days.
    max_fund_age_in_months: int = 8


def release_portfolios(
    months: Sequence[ImportedMonth],
    expanded_portfolios: Iterable[ExpandedPortfolio],
    deliveries: Deliveries,
    fund_list: Iterable[ListedFund],
    limits: ReleaseLimits,
) -> list[PortfolioRecord]:
    """One record for each fund of the list and month, since the first that the fund delivered."""
    expanded = {(portfolio.cnpj, portfolio.reference_date): portfolio for portfolio in expanded_portfolios}
    listed = {fund.cnpj for fund in fund_list}
    records: list[PortfolioRecord] = [
        _decide(portfolio, expanded.get((portfolio.cnpj, month.reference_date)), limits)
        for month in months
        for portfolio in month.portfolios
        if portfolio.cnpj in listed
    ]
    records += _find_missing({month.reference_date for month in months}, deliveries, listed)

    # Managers deliver during the month that follows, so nobody is late in the newest one.
    newest = max((month.reference_date for month in months if month.portfolios), default=date.min)
    return [record for record in records if not _is_late(record) or record.reference_date < newest]


def _decide(portfolio: Portfolio, expanded: ExpandedPortfolio | None, limits: ReleaseLimits) -> PortfolioRecord:
    """``expanded`` is None when the portfolio was rejected."""

    def block(reason: BlockReason, detail: str | None, hidden_until: date | None = None) -> BlockedPortfolio:
        return BlockedPortfolio(
            portfolio.cnpj, portfolio.reference_date, portfolio.fund_name, reason, detail, hidden_until
        )

    if expanded is None:
        return block(BlockReason.REJECTED, portfolio.rejection_reason)
    if expanded.unavailable_percentage > limits.max_unavailable * 100:
        share = f"{expanded.unavailable_percentage:.2f} % of the portfolio"
        if expanded.hidden_until:
            return block(BlockReason.HIDDEN, f"{share} is hidden.", expanded.hidden_until)
        return block(BlockReason.NOT_DELIVERED, f"{share} is in funds that are late.")
    age = limits.max_etf_age_in_months if portfolio.is_etf else limits.max_fund_age_in_months
    return ReleasedPortfolio(
        cnpj=portfolio.cnpj,
        reference_date=portfolio.reference_date,
        fund_name=portfolio.fund_name,
        net_asset_value=portfolio.net_asset_value,
        hidden_percentage=expanded.hidden_percentage,
        hidden_until=expanded.hidden_until,
        undetailed_percentage=expanded.undetailed_percentage,
        presentation=expanded.presentation,
        display_until=end_of_month(portfolio.reference_date, age),
        holdings=expanded.holdings,
    )


def _find_missing(
    months: Collection[date], deliveries: Deliveries, listed: Collection[Cnpj]
) -> Iterator[BlockedPortfolio]:
    """The months without a portfolio of the funds that delivered before."""
    last_deliveries: dict[Cnpj, Delivery] = {}
    for reference_date in sorted(deliveries):
        for cnpj in listed:
            if delivery := deliveries[reference_date].get(cnpj):
                last_deliveries[cnpj] = delivery
            elif (last := last_deliveries.get(cnpj)) and reference_date in months:
                yield BlockedPortfolio(cnpj, reference_date, last.name, BlockReason.NOT_DELIVERED)


def _is_late(record: PortfolioRecord) -> bool:
    return isinstance(record, BlockedPortfolio) and record.reason is BlockReason.NOT_DELIVERED
