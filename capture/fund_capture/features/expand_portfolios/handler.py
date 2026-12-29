"""Opens the funds inside the portfolios of the list.

A fund that delivers late, or that stops hiding, changes the portfolios of all that invest in it: every month is opened
again in every run.
"""

from collections.abc import Collection, Iterable, Mapping
from datetime import date

from fund_capture.features.expand_portfolios.look_through import ExpansionLimits, expand
from fund_capture.features.expand_portfolios.month_view import view_month
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Deliveries, ExpandedPortfolio, ImportedMonth, ListedFund, NamedAsset
from fund_capture.shared.months import end_of_month


def expand_portfolios(
    months: Iterable[ImportedMonth],
    deliveries: Deliveries,
    assets: Mapping[AssetKey, NamedAsset],
    fund_list: Collection[ListedFund],
    limits: ExpansionLimits,
) -> list[ExpandedPortfolio]:
    """The portfolios that were rejected are left out."""
    unidentified = {key for key, asset in assets.items() if not asset.is_identified}
    portfolios = []
    for month in months:
        late_funds = _find_late_funds(month.reference_date, deliveries)
        view = view_month(month.reference_date, month.portfolios, late_funds, unidentified)
        portfolios += [expand(fund.cnpj, view, limits) for fund in fund_list if fund.cnpj in view.funds]
    return portfolios


def _find_late_funds(reference_date: date, deliveries: Deliveries) -> set[Cnpj]:
    """Funds that delivered in the two months before and not in this one yet.

    A single month says little: FIPs and FIDCs deliver once per quarter. An ETF is shown as a single line, whether it
    delivered or not.
    """
    delivered, last_month, month_before = (deliveries.get(end_of_month(reference_date, -age), {}) for age in range(3))
    return {cnpj for cnpj in last_month.keys() & month_before.keys() - delivered.keys() if not last_month[cnpj].is_etf}
