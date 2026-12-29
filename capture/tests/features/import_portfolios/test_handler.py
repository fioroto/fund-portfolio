import logging
from collections.abc import Iterator
from concurrent.futures import Executor, ThreadPoolExecutor
from datetime import date
from decimal import Decimal
from pathlib import Path

import pytest

from fund_capture.features.import_portfolios.handler import ImportedPortfolios, import_portfolios
from fund_capture.features.import_portfolios.portfolio_checker import Limits
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.model import ListedFund
from tests.support.cda_excerpt import BOVA11, FEEDER_FUND, IVVB11, MASTER_FUND, CdaExcerpt

TODAY = date(2026, 12, 25)
SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)


@pytest.fixture
def store(tmp_path: Path) -> FileStore:
    """The excerpt of November, and the same funds in the two months before."""
    store = FileStore(tmp_path)
    for month in (SEPTEMBER, OCTOBER, NOVEMBER):
        save(store, month, CdaExcerpt())
    return store


@pytest.fixture
def executor() -> Iterator[Executor]:
    with ThreadPoolExecutor(1) as executor:
        yield executor


def save(store: FileStore, month: date, excerpt: CdaExcerpt | bytes) -> None:
    content = excerpt if isinstance(excerpt, bytes) else excerpt.move_to(month).to_zip()
    store.save(f"cda_fi_{month:%Y%m}.zip", content, None)


def run(store: FileStore, executor: Executor, *funds: Cnpj) -> ImportedPortfolios:
    return import_portfolios(store, TODAY, [ListedFund(cnpj) for cnpj in funds or [IVVB11]], Limits(), executor)


def net_asset_values(imported: ImportedPortfolios) -> dict[Cnpj, str]:
    """Of the newest month."""
    return {portfolio.cnpj: str(portfolio.net_asset_value) for portfolio in imported.months[-1].portfolios}


def reasons(imported: ImportedPortfolios) -> dict[Cnpj, str | None]:
    """Of the newest month."""
    return {portfolio.cnpj: portfolio.rejection_reason for portfolio in imported.months[-1].portfolios}


def test_imports_the_funds_of_the_list_and_the_funds_inside_them(store: FileStore, executor: Executor) -> None:
    imported = run(store, executor, IVVB11, FEEDER_FUND)

    (month,) = imported.months
    assert month.reference_date == NOVEMBER
    assert {portfolio.cnpj for portfolio in month.portfolios} == {IVVB11, FEEDER_FUND, MASTER_FUND}
    assert imported.failures == []


def test_knows_everyone_who_delivered_in_each_month(store: FileStore, executor: Executor) -> None:
    save(store, OCTOBER, CdaExcerpt().remove_fund(BOVA11))

    deliveries = run(store, executor).deliveries

    assert sorted(deliveries) == [SEPTEMBER, OCTOBER, NOVEMBER]
    assert [BOVA11 in deliveries[month] for month in sorted(deliveries)] == [True, False, True]
    assert deliveries[NOVEMBER][BOVA11].is_etf


def test_a_month_waits_for_the_two_before_it(
    tmp_path: Path, executor: Executor, caplog: pytest.LogCaptureFixture
) -> None:
    store = FileStore(tmp_path)
    save(store, OCTOBER, CdaExcerpt())
    save(store, NOVEMBER, CdaExcerpt())

    with caplog.at_level(logging.WARNING):
        assert run(store, executor).months == []
    assert "cda_fi_202611.zip was left for another run" in caplog.text

    save(store, SEPTEMBER, CdaExcerpt())
    assert [month.reference_date for month in run(store, executor).months] == [NOVEMBER]


@pytest.mark.parametrize("damage", ["web page", "half of the file", "one file missing", "column missing"])
def test_a_broken_file_gives_way_to_the_version_before_it(store: FileStore, executor: Executor, damage: str) -> None:
    run(store, executor)
    corrected = CdaExcerpt().replace("8283122873.20", "8283122999.20")
    content = corrected.to_zip()
    broken = {
        "web page": b"<!DOCTYPE html>",
        "half of the file": content[: len(content) // 2],
        "one file missing": CdaExcerpt().remove_file("cda_fie").to_zip(),
        "column missing": CdaExcerpt().replace("CD_SELIC", "CODIGO_SELIC").to_zip(),
    }
    save(store, NOVEMBER, broken[damage])

    imported = run(store, executor)

    assert [failure.partition(":")[0] for failure in imported.failures] == ["cda_fi_202611.zip was refused"]
    assert net_asset_values(imported) == {IVVB11: "8283122873.20"}

    save(store, NOVEMBER, content)
    imported = run(store, executor)
    assert (imported.failures, net_asset_values(imported)) == ([], {IVVB11: "8283122999.20"})


def test_a_portfolio_that_does_not_add_up_has_the_reason_and_no_holdings(store: FileStore, executor: Executor) -> None:
    save(store, NOVEMBER, CdaExcerpt().replace("8272629586.85", "4000000000.00"))

    ((portfolio,),) = (month.portfolios for month in run(store, executor).months)

    assert portfolio.rejection_reason == "The weights add up to 48.42 % of the net asset value."
    assert portfolio.holdings == ()


def test_the_portfolio_of_october_delivered_again_as_november_is_rejected(store: FileStore, executor: Executor) -> None:
    save(store, NOVEMBER, CdaExcerpt().replace("8283122873.20", "8283122873.19"))

    assert reasons(run(store, executor, IVVB11, BOVA11)) == {
        IVVB11: "The net asset value is that of the last portfolio, to the cent.",
        BOVA11: None,
    }


def test_the_last_portfolio_may_be_older_than_a_month(store: FileStore, executor: Executor) -> None:
    save(store, OCTOBER, CdaExcerpt().remove_fund(IVVB11))
    save(store, NOVEMBER, CdaExcerpt().replace("8283122873.20", "8283122873.18"))

    assert reasons(run(store, executor))[IVVB11]


def test_reads_the_real_weights(store: FileStore, executor: Executor) -> None:
    ((portfolio,),) = (month.portfolios for month in run(store, executor).months)

    assert [holding.weight for holding in portfolio.holdings] == [
        *(Decimal("99.873317"), Decimal("0.142940"), Decimal("0.016793"), Decimal("-0.033050"))
    ]
