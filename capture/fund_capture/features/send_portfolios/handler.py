"""Leaves the API with the portfolios that this run chose: removes, creates and replaces what is different."""

import logging
from collections import Counter
from collections.abc import Iterator, Mapping, Sequence
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from itertools import chain, islice
from typing import Any, NamedTuple

from fund_capture.features.send_portfolios.content import to_content
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import NoAnswerError, RefusedError
from fund_capture.shared.model import FinalPortfolio, NamedAsset, Selection
from fund_capture.shared.portfolio_api import PortfolioApi, Registered

_CONNECTIONS = 8
_BATCH_SIZE = 32

_log = logging.getLogger(__name__)


@dataclass(frozen=True, slots=True)
class SendLimits:
    #: Nothing is sent when more than this fraction of the portfolios that the API has would be removed at once.
    #: Managers do not hide so much in a day: something changed in the files or in the program.
    max_removed_at_once: Decimal = Decimal("0.20")


class _Change(NamedTuple):
    cnpj: Cnpj
    reference_date: date

    #: None when the portfolio has to leave.
    content: dict[str, Any] | None = None

    @property
    def action(self) -> str:
        return "registered" if self.content else "removed"


def send_portfolios(
    api: PortfolioApi, selection: Selection, assets: Mapping[AssetKey, NamedAsset], limits: SendLimits
) -> list[str]:
    """Returns what went wrong. What was not sent goes in the next run."""
    registered = api.read_registered()
    removals = [_Change(cnpj, month) for cnpj, month in selection.refused if (cnpj, month) in registered]

    # The funds and months that this run did not look at do not count.
    total = len(removals) + sum((item.cnpj, item.reference_date) in registered for item in selection.chosen)
    if len(removals) > limits.max_removed_at_once * total:
        return [f"{len(removals)} of the {total} portfolios in the API would be removed at once. Nothing was sent."]

    changes = chain(removals, _find_different(selection.chosen, registered, assets))
    failures: list[str] = []
    sent: Counter[str] = Counter()
    with ThreadPoolExecutor(_CONNECTIONS) as executor:
        while batch := list(islice(changes, _BATCH_SIZE)):
            results = list(executor.map(lambda change: _send(api, change), batch))
            sent.update(change.action for change, failure in zip(batch, results, strict=True) if failure is None)
            refused = [failure for failure in results if failure]
            failures += refused
            if len(refused) == _BATCH_SIZE:
                failures.append("The API is refusing everything. The rest was left for the next run.")
                break
    _log.info("%d portfolios registered and %d removed.", sent["registered"], sent["removed"])
    return failures


def _find_different(
    portfolios: Sequence[FinalPortfolio], registered: Registered, assets: Mapping[AssetKey, NamedAsset]
) -> Iterator[_Change]:
    """The newest months come first: if the run stops halfway, the screen already has what matters most."""
    for portfolio in sorted(portfolios, key=lambda portfolio: portfolio.reference_date, reverse=True):
        content = to_content(portfolio, assets)
        if registered.get((portfolio.cnpj, portfolio.reference_date)) != content["contentHash"]:
            yield _Change(portfolio.cnpj, portfolio.reference_date, content)


def _send(api: PortfolioApi, change: _Change) -> str | None:
    """Returns what went wrong."""
    try:
        if change.content:
            api.register(change.cnpj, change.reference_date, change.content)
        else:
            api.remove(change.cnpj, change.reference_date)
    except (NoAnswerError, RefusedError) as error:
        return f"The portfolio of {change.cnpj} of {change.reference_date} was not {change.action}: {error}"
    return None
