import pytest

from fund_capture.shared.plain_text import without_accents


@pytest.mark.parametrize(
    ("text", "expected"),
    [("AÇÕES", "ACOES"), ("Índice", "Indice"), ("plain", "plain"), ("São Tomé e Príncipe", "Sao Tome e Principe")],
)
def test_removes_the_accents_and_keeps_the_letters(text: str, expected: str) -> None:
    assert without_accents(text) == expected
