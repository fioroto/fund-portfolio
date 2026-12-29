from datetime import date

import pytest

from fund_capture.features.name_assets import issuer_name
from fund_capture.features.name_assets.declarations import Declarations, Statement
from fund_capture.shared import asset_key
from fund_capture.shared.model import AssetType, Declaration


def choose(*names: tuple[str, int]) -> str | None:
    deposit = Declaration(asset_key.create("DEPOSIT", "CDB"), AssetType.BANK_DEPOSIT, "CDB/ RDB")
    return issuer_name.choose(
        Declarations(Statement(deposit._replace(issuer_name=name), date(2026, 11, 30), funds) for name, funds in names)
    )


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("BCO DAYCOVAL S/A", "Banco Daycoval"),
        ("PORTOSEG S/A - CREDITO, FINANCIAMENTO E INVESTIMENTO", "Portoseg"),
        ("MERCADO CREDITO SO. CR. FINAN. E IN", "Mercado Crédito"),
        ("NBC BANK BRASIL SA BANCO MULTIPLO", "NBC Bank Brasil"),
        ("*** A Definir ***", None),
        ("SEM DEFINICAO", None),
    ],
)
def test_keeps_what_people_call_the_issuer(text: str, expected: str | None) -> None:
    assert choose((text, 1)) == expected


def test_a_name_cut_by_the_system_of_the_manager_gives_way_to_the_whole_one() -> None:
    assert choose(("BANCO C6 CONSIG", 90), ("BANCO C6 CONSIGNADO S.A.", 3)) == "Banco C6 Consignado"
    assert choose(("BANCO C6 CONSIG", 90)) == "Banco C6 Consig"
    assert choose(("BANCO C6 S.A.", 90), ("BANCO C6 CONSIGNADO S.A.", 3)) == "Banco C6"
