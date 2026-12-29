import pytest

from fund_capture.shared.cnpj import parse_cnpj


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("10.406.511/0001-61", "10406511000161"),
        ("10406511000161", "10406511000161"),
        (" 00.000.000/0001-91 ", "00000000000191"),
        ("12.ABC.345/01DE-35", "12ABC34501DE35"),
        ("12abc34501de35", "12ABC34501DE35"),
    ],
)
def test_keeps_only_the_characters_that_identify(text: str, expected: str) -> None:
    assert parse_cnpj(text) == expected


@pytest.mark.parametrize(
    "text", [None, "", "1040651100016", "104065110001611", "12ABC34501DE3A", "10,406,511/0001-61", "1040651100016١"]
)
def test_refuses_what_is_not_a_cnpj(text: str | None) -> None:
    assert parse_cnpj(text) is None
