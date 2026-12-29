"""Asks CVM what changed and keeps the new versions.

It compares with what is already here, so a day without running is recovered by the next one.
"""

import logging
from datetime import date

from fund_capture.shared.cvm_catalog import (
    SourceFile,
    company_register,
    portfolio_files,
    reference_forms,
    registration_forms,
)
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.http_client import HttpClient, NoAnswerError

#: After this many files in a row without an answer, CVM is down and the rest waits for the next run.
_MAX_UNANSWERED = 3

_log = logging.getLogger(__name__)


def download_source_files(http: HttpClient, base_address: str, store: FileStore, today: date) -> list[str]:
    """Returns what went wrong. The versions that are already here stay in use."""
    failures: list[str] = []
    unanswered = 0
    for file in [
        *portfolio_files(today),
        company_register(),
        *registration_forms(today),
        *reference_forms(today),
    ]:
        try:
            failure = _download(http, base_address, store, file)
        except NoAnswerError as error:
            failures.append(f"{file.name} could not be downloaded: {error}")
            unanswered += 1
            if unanswered == _MAX_UNANSWERED:
                failures.append("CVM is not answering. The remaining files were left for the next run.")
                break
            continue
        unanswered = 0
        if failure:
            failures.append(failure)
    return failures


def _download(http: HttpClient, base_address: str, store: FileStore, file: SourceFile) -> str | None:
    etag = store.find_etag(file.name)
    path = f"{file.folder}/{file.name}"
    headers = {"If-None-Match": etag} if etag else {}
    response = http.send("GET", base_address + path, headers, follow_redirects=True)
    if response.is_success:
        store.save(file.name, response.body, response.etag)
        _log.info("%s: new version, with %.1f MB.", file.name, len(response.body) / 1e6)
        return None
    if response.status == 304 or (response.status == 404 and file.may_be_missing):
        return None
    if response.status == 404:
        return f"CVM does not have {path}."
    return f"{file.name} could not be downloaded: {response.describe()}"
