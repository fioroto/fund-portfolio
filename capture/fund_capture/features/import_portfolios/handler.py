"""Reads the portfolios of each month: those of the funds of the list and of the funds inside them.

First comes who delivered in each month, which takes two seconds, and then the months themselves, several at a time. A
month can only be judged next to the ones before it.
"""

import logging
from collections.abc import Collection, Mapping
from concurrent.futures import Executor
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from functools import partial
from pathlib import Path
from typing import NamedTuple

from fund_capture.features.import_portfolios.cda_archive import CdaArchive
from fund_capture.features.import_portfolios.cda_reader import read_month
from fund_capture.features.import_portfolios.portfolio_checker import Limits, check_month
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.cvm_catalog import EARLIER_MONTHS, SourceFile, portfolio_files
from fund_capture.shared.cvm_files import open_zip
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.model import Deliveries, Delivery, ImportedMonth, ListedFund
from fund_capture.shared.months import end_of_month

_log = logging.getLogger(__name__)


@dataclass(frozen=True, slots=True)
class ImportedPortfolios:
    #: From the oldest to the newest.
    months: list[ImportedMonth]

    #: Also of the months that were not imported.
    deliveries: Deliveries
    failures: list[str]


class _Task(NamedTuple):
    """What a process needs to read a month."""

    file: SourceFile
    last_net_asset_values: Mapping[Cnpj, Decimal]


def import_portfolios(
    store: FileStore, today: date, fund_list: Collection[ListedFund], limits: Limits, executor: Executor
) -> ImportedPortfolios:
    files = portfolio_files(today)
    failures: list[str] = []
    deliveries: dict[date, Mapping[Cnpj, Delivery]] = {}
    tasks: list[_Task] = []
    last_net_asset_values: dict[Cnpj, Decimal] = {}
    for file, (delivered, failure) in zip(files, executor.map(partial(_find_deliveries, store), files), strict=True):
        if failure:
            failures.append(failure)
        if delivered is None:
            continue
        reference_date, funds = delivered
        if all(end_of_month(reference_date, -age) in deliveries for age in range(1, EARLIER_MONTHS + 1)):
            tasks.append(_Task(file, last_net_asset_values.copy()))
        elif file not in files[:EARLIER_MONTHS]:
            _log.warning("%s was left for another run: the two months before it are not both here.", file.name)
        deliveries[reference_date] = funds
        last_net_asset_values |= {cnpj: fund.net_asset_value for cnpj, fund in funds.items()}

    months: list[ImportedMonth] = []
    for month, failure in executor.map(partial(_import_month, store, fund_list, limits), tasks):
        if failure:
            failures.append(failure)
        if month:
            months.append(month)
            _log.info("%s: %d portfolios.", month.reference_date, len(month.portfolios))
    return ImportedPortfolios(months, deliveries, failures)


def _find_deliveries(
    store: FileStore, file: SourceFile
) -> tuple[tuple[date, Mapping[Cnpj, Delivery]] | None, str | None]:
    def read(path: Path) -> tuple[date, Mapping[Cnpj, Delivery]]:
        with open_zip(path) as files:
            archive = CdaArchive(files, file.period)
            return archive.reference_date, archive.funds

    return store.read(file.name, read, to_the_end=False)


def _import_month(
    store: FileStore, fund_list: Collection[ListedFund], limits: Limits, task: _Task
) -> tuple[ImportedMonth | None, str | None]:
    def read(path: Path) -> ImportedMonth:
        month = read_month(path, task.file.period, fund_list, limits.max_price_difference)
        portfolios = check_month(month, task.last_net_asset_values, limits)
        return ImportedMonth(month.reference_date, portfolios, month.declarations)

    return store.read(task.file.name, read)
