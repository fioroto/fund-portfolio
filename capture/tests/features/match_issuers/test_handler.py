from datetime import date
from pathlib import Path

import pytest

from fund_capture.features.match_issuers.handler import match_issuers
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.model import AssetType, Declaration, ImportedMonth
from tests.support import company_excerpt

TODAY = date(2026, 12, 25)
BPAC11 = Declaration(
    asset_key.equity("BPAC11"), AssetType.UNIT, asset_code="BPAC11", issuer_cnpj=Cnpj("30306294000145")
)
PFOR16 = Declaration(
    asset_key.debenture("PFOR16"),
    AssetType.DEBENTURE,
    asset_code="PFOR16",
    start_date=date(2025, 7, 15),
    maturity_date=date(2030, 7, 15),
)
MONTHS = [ImportedMonth(date(2026, 11, 30), [], [(BPAC11, 8), (PFOR16, 1)])]


@pytest.fixture
def store(tmp_path: Path) -> FileStore:
    store = FileStore(tmp_path)
    store.save("cad_cia_aberta.csv", company_excerpt.register(), None)
    store.save("fca_cia_aberta_2026.zip", company_excerpt.registration_forms(), None)
    store.save("fre_cia_aberta_2026.zip", company_excerpt.reference_forms(), None)
    return store


def names(store: FileStore) -> tuple[dict[str, tuple[str | None, bool]], list[str]]:
    issuers, failures = match_issuers(store, TODAY, MONTHS)
    return {issuer.issuer_code: (issuer.legal_name, issuer.is_declared) for issuer in issuers}, failures


def test_links_the_codes_to_the_companies(store: FileStore) -> None:
    issuers, failures = names(store)

    assert issuers["BPAC"] == ("BCO BTG PACTUAL S.A.", True)
    assert issuers["RENT"] == ("Localiza Rent a Car S.A.", True)
    assert issuers["PFOR"] == ("PRIO Forte S.A.", False)
    assert failures == []


def test_a_broken_file_gives_way_to_the_version_before_it(store: FileStore) -> None:
    names(store)
    store.save("fre_cia_aberta_2026.zip", b"<!DOCTYPE html>", None)

    issuers, failures = names(store)

    # Prio Forte only appears in the reference forms.
    assert issuers["PFOR"] == ("PRIO Forte S.A.", False)
    assert [failure.partition(":")[0] for failure in failures] == ["fre_cia_aberta_2026.zip was refused"]


def test_the_newest_year_wins(store: FileStore) -> None:
    older = company_excerpt.registration_forms("Localiza Rent a Car S.A.", "Total Fleet S.A.")
    store.save("fca_cia_aberta_2025.zip", older, None)

    issuers, failures = names(store)

    assert issuers["RENT"] == ("Localiza Rent a Car S.A.", True)
    assert failures == []
