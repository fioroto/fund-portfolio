"""Links the first letters of each code to the company that issued it.

Starts from zero in every run: the files are few, and a company that corrects its form changes the result of the others.
"""

from collections.abc import Sequence
from datetime import date

from fund_capture.features.match_issuers.company_files import (
    CompanyFile,
    read_reference_forms,
    read_register,
    read_registration_forms,
)
from fund_capture.features.match_issuers.held_securities import find_held_debentures, find_held_shares
from fund_capture.features.match_issuers.issuer_matcher import match_codes
from fund_capture.shared.cvm_catalog import company_register, reference_forms, registration_forms
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.model import ImportedMonth, Issuer


def match_issuers(store: FileStore, today: date, months: Sequence[ImportedMonth]) -> tuple[list[Issuer], list[str]]:
    """The issuers, and why any file was refused."""
    sources = (
        [(company_register(), read_register)]
        + [(file, read_registration_forms) for file in registration_forms(today)]
        + [(file, read_reference_forms) for file in reference_forms(today)]
    )
    files: list[CompanyFile] = []
    failures: list[str] = []
    for source, reader in sources:
        content, failure = store.read(source.name, reader)
        if content:
            files.append(content)
        if failure:
            failures.append(failure)
    return match_codes(files, find_held_debentures(months), find_held_shares(months)), failures
