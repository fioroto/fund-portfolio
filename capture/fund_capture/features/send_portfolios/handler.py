"""Registers in the API what changed since the last run."""

import logging
from collections import Counter
from collections.abc import Iterator, Mapping, Sequence
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from itertools import islice
from typing import Any, NamedTuple

from fund_capture.features.send_portfolios.content import add_origin, compute_hash, to_content
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import NoAnswerError, RefusedError
from fund_capture.shared.model import BlockedPortfolio, BlockReason, NamedAsset, PortfolioRecord
from fund_capture.shared.portfolio_api import PortfolioApi, RegisteredPortfolio

_CONNECTIONS = 8
_BATCH_SIZE = 32

_log = logging.getLogger(__name__)

Registered = Mapping[tuple[Cnpj, date], RegisteredPortfolio]


@dataclass(frozen=True, slots=True)
class SendLimits:
    #: Nothing is sent when more than this fraction of the released portfolios would be blocked at once. Managers do not
    #: hide so much in a day: something changed in the files or in the program.
    max_blocked_at_once: Decimal = Decimal("0.20")


class _Change(NamedTuple):
    cnpj: Cnpj
    reference_date: date
    content: dict[str, Any]


def send_portfolios(
    api: PortfolioApi, records: Sequence[PortfolioRecord], assets: Mapping[AssetKey, NamedAsset], limits: SendLimits
) -> list[str]:
    """Returns what went wrong. What was not sent goes in the next run."""
    registered = api.read_registered()
    if failure := _find_too_many_blocked(records, registered, limits):
        return [failure]

    changes = _find_changes(records, registered, assets)
    failures: list[str] = []
    sent = 0
    with ThreadPoolExecutor(_CONNECTIONS) as executor:
        while batch := list(islice(changes, _BATCH_SIZE)):
            refused = [failure for failure in executor.map(lambda change: _send(api, change), batch) if failure]
            failures += refused
            sent += len(batch) - len(refused)
            if len(refused) == len(batch):
                failures.append("The API is not taking any portfolio. The rest was left for the next run.")
                break
    _log.info("%d portfolios sent, of %d: %s.", sent, len(records), _summarize(records))
    return failures


def _find_changes(
    records: Sequence[PortfolioRecord], registered: Registered, assets: Mapping[AssetKey, NamedAsset]
) -> Iterator[_Change]:
    """The newest months come first: if the run stops halfway, the screen already has what matters most."""
    for record in sorted(records, key=lambda record: record.reference_date, reverse=True):
        known = registered.get((record.cnpj, record.reference_date))
        if known and _says_less(record, known):
            continue
        content = to_content(record, assets)
        if known is None or known.content_hash != compute_hash(content):
            yield _Change(record.cnpj, record.reference_date, add_origin(content, record.reference_date))


def _says_less(record: PortfolioRecord, known: RegisteredPortfolio) -> bool:
    """CVM may remake a month without a fund that was there. What the manager had delivered still counts."""
    return _is_late(record) and known.block_reason != BlockReason.NOT_DELIVERED


def _is_late(record: PortfolioRecord) -> bool:
    return isinstance(record, BlockedPortfolio) and record.reason is BlockReason.NOT_DELIVERED


def _find_too_many_blocked(
    records: Sequence[PortfolioRecord], registered: Registered, limits: SendLimits
) -> str | None:
    released = [
        record
        for record in records
        if (known := registered.get((record.cnpj, record.reference_date))) and known.is_released
    ]
    blocked = sum(isinstance(record, BlockedPortfolio) and not _is_late(record) for record in released)
    if blocked <= limits.max_blocked_at_once * len(released):
        return None
    return f"{blocked} of the {len(released)} released portfolios would be blocked at once. Nothing was sent."


def _send(api: PortfolioApi, change: _Change) -> str | None:
    try:
        api.register(change.cnpj, change.reference_date, change.content)
    except (NoAnswerError, RefusedError) as error:
        return f"The portfolio of {change.cnpj} of {change.reference_date} was not registered: {error}"
    return None


def _summarize(records: Sequence[PortfolioRecord]) -> str:
    counts = Counter(record.reason if isinstance(record, BlockedPortfolio) else "Released" for record in records)
    return ", ".join(f"{count} {name}" for name, count in counts.most_common())
