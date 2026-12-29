from datetime import date
from pathlib import Path

import pytest

from fund_capture.features.download_source_files.handler import download_source_files
from fund_capture.shared.cvm_files import InvalidFileError
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.http_client import HttpClient
from tests.support.fake_cvm import FakeCvm
from tests.support.local_server import Answer, LocalServer

TODAY = date(2026, 12, 25)
OLDEST, PREVIOUS, NEWEST = "cda_fi_202510.zip", "cda_fi_202610.zip", "cda_fi_202611.zip"
FILE_COUNT = 14 + 1 + 17 + 9


class Download:
    """The slice with a CVM that has every file."""

    def __init__(self, http: HttpClient, address: str, store: FileStore) -> None:
        self.store = store
        self._http = http
        self._address = address

    def run(self) -> list[str]:
        return download_source_files(self._http, self._address, self.store, TODAY)

    def read(self, name: str) -> bytes | None:
        return self.store.read(name, Path.read_bytes)[0]


@pytest.fixture
def download(http: HttpClient, cvm: FakeCvm, cvm_address: str, tmp_path: Path) -> Download:
    cvm.publish_excerpts(TODAY)
    return Download(http, cvm_address, FileStore(tmp_path))


def test_downloads_everything_once_and_then_only_what_changed(download: Download, cvm: FakeCvm) -> None:
    assert download.run() == []
    assert (len(cvm.sent), cvm.sent[0]) == (FILE_COUNT, OLDEST)

    cvm.forget_requests()
    assert download.run() == []
    assert (cvm.sent, cvm.not_modified_count) == ([], FILE_COUNT)

    cvm.publish(NEWEST, b"second version")
    assert download.run() == []
    assert cvm.sent == [NEWEST]
    assert download.read(NEWEST) == b"second version"


def test_follows_cvm_when_the_files_change_address(
    http: HttpClient, download: Download, cvm: FakeCvm, cvm_address: str
) -> None:
    with LocalServer(lambda request: Answer(301, headers={"Location": cvm_address + request.path[1:]})) as old:
        assert download_source_files(http, f"{old.address}/", download.store, TODAY) == []

    assert len(cvm.sent) == FILE_COUNT


def test_tries_again_when_the_transfer_is_cut_or_the_server_fails(download: Download, cvm: FakeCvm) -> None:
    cvm.publish(NEWEST, b"the whole content")
    cvm.cut_next_transfer(NEWEST)
    cvm.fail_next(PREVIOUS, 503, times=3)

    assert download.run() == []

    assert download.read(NEWEST) == b"the whole content"
    assert download.read(PREVIOUS)


def test_one_file_with_problems_does_not_stop_the_others(download: Download, cvm: FakeCvm) -> None:
    cvm.fail_next(OLDEST, 500, times=100)
    cvm.fail_next(PREVIOUS, 403)

    assert download.run() == [
        f"{OLDEST} could not be downloaded: status 500. <h1> Try later </h1>",
        f"{PREVIOUS} could not be downloaded: status 403. <h1> Try later </h1>",
    ]
    assert len(cvm.sent) == FILE_COUNT - 2


def test_gives_up_after_three_files_without_an_answer_and_recovers_in_the_next_run(
    download: Download, cvm: FakeCvm
) -> None:
    for name in (OLDEST, "cda_fi_202511.zip", "cda_fi_202512.zip"):
        cvm.fail_next(name, 502, times=4)

    failures = download.run()
    assert (len(failures), cvm.sent) == (4, [])
    assert failures[-1] == "CVM is not answering. The remaining files were left for the next run."

    assert download.run() == []
    assert len(cvm.sent) == FILE_COUNT


def test_only_the_newest_files_may_be_missing(download: Download, cvm: FakeCvm) -> None:
    for name in (NEWEST, "fca_cia_aberta_2026.zip", "fre_cia_aberta_2026.zip"):
        cvm.remove(name)
    assert download.run() == []

    cvm.remove(PREVIOUS)
    assert download.run() == [f"CVM does not have FI/DOC/CDA/DADOS/{PREVIOUS}."]


def test_asks_again_for_a_refused_file_even_if_it_did_not_change(download: Download, cvm: FakeCvm) -> None:
    def refuse(path: Path) -> None:
        raise InvalidFileError(path)

    download.run()
    download.store.read(NEWEST, refuse)
    cvm.forget_requests()

    assert download.run() == []

    assert cvm.sent == [NEWEST]
