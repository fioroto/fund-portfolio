"""Separates the portfolios that are good enough to be shown from the ones that are not.

The latest file of CVM decides for each month: what the manager hid or broke after a good delivery is no longer there,
and has to leave the API too.
"""

import logging
from collections.abc import Iterable
from dataclasses import dataclass
from datetime import date
from decimal import Decimal

from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    ExpandedPortfolio,
    FinalPortfolio,
    ImportedMonth,
    ListedFund,
    Portfolio,
    Selection,
)

_log = logging.getLogger(__name__)


@dataclass(frozen=True, slots=True)
class SelectionLimits:
    #: A portfolio is not good enough when the investor would not see more than this fraction of it.
    max_unavailable: Decimal = Decimal("0.20")


def select_portfolios(
    months: Iterable[ImportedMonth],
    expanded_portfolios: Iterable[ExpandedPortfolio],
    fund_list: Iterable[ListedFund],
    limits: SelectionLimits,
) -> Selection:
    """Looks only at the funds of the list. The log says why each portfolio was left out."""
    expanded = {(portfolio.cnpj, portfolio.reference_date): portfolio for portfolio in expanded_portfolios}
    listed = {fund.cnpj for fund in fund_list}
    limit = limits.max_unavailable * 100
    chosen: list[FinalPortfolio] = []
    refused: list[tuple[Cnpj, date]] = []
    waiting = 0
    for portfolio in (portfolio for month in months for portfolio in month.portfolios if portfolio.cnpj in listed):
        key = portfolio.cnpj, portfolio.reference_date
        opened = expanded.get(key)
        if opened is None:
            refused.append(key)
            _log.info("%s of %s was left out. %s", *key, portfolio.rejection_reason)
        elif opened.unavailable_percentage <= limit:
            chosen.append(_finish(portfolio, opened))
        elif opened.unavailable_percentage - opened.late_percentage <= limit:
            # It would be good if the funds inside it had delivered. CVM may also remake a month without a fund that was
            # there, and then what the API has from before still counts.
            waiting += 1
            _log.info("%s of %s was left out. %.2f %% of it is in funds that are late.", *key, opened.late_percentage)
        else:
            refused.append(key)
            until = f" until {opened.unavailable_until}" if opened.unavailable_until else ""
            _log.info("%s of %s was left out. %.2f %% of it is hidden%s.", *key, opened.unavailable_percentage, until)
    _log.info("%d portfolios are good, %d are not and %d wait for late funds.", len(chosen), len(refused), waiting)
    return Selection(chosen, refused)


def _finish(portfolio: Portfolio, opened: ExpandedPortfolio) -> FinalPortfolio:
    return FinalPortfolio(
        cnpj=portfolio.cnpj,
        reference_date=portfolio.reference_date,
        fund_name=portfolio.fund_name,
        net_asset_value=portfolio.net_asset_value,
        hidden_percentage=opened.hidden_percentage,
        hidden_until=opened.hidden_until,
        holdings=opened.holdings,
    )
