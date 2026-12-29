from datetime import date

import pytest

from fund_capture.features.name_assets import free_text


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("9PSA C - PARSAN S.A - 9PSA C", "Parsan"),
        ("AÇÕES - BRAVEO S.A.", "Braveo"),
        ("A es - BRAVEO S.A.", "Braveo"),
        ("BORNLOGIC A ES", "Bornlogic"),
        ("CRIPTOATIVOS", "Criptoativos"),
        ("EQC016870697C5117475", "EQC016870697C5117475"),
    ],
)
def test_takes_the_name_out_of_what_the_manager_typed(text: str, expected: str) -> None:
    assert free_text.to_name(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("DEBENTURES / ISIN: BRLIGTDBS0L2 / 15/12/2037", date(2037, 12, 15)),
        ("TERM3/BPAN/160217/230226/59285411000113", None),
        ("LFT 31/02/2037", None),
        (None, None),
    ],
)
def test_finds_the_date_in_the_text(text: str | None, expected: date | None) -> None:
    assert free_text.find_date(text) == expected
