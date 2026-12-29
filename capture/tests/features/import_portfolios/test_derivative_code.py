from datetime import date

import pytest

from fund_capture.features.import_portfolios.derivative_code import find_future, find_option


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("DI1F28", "DI1F28"),
        ("DI1FUTF28", "DI1F28"),
        ("FUT DI1/F28", "DI1F28"),
        ("DI FUTURO BMF - 03/01/2028", "DI1F28"),
        ("WDOFF27", "WDOF27"),
        ("Mini Dolar Futuro BMF - 04/01/2027", "WDOF27"),
        ("OURO FUTURO BMF - 04/01/2027", None),
        ("FUT DAP/Q60", "DAPQ60"),
        ("FUTURO IBRX50 - FUT BRI", None),
        ("FUTURO", None),
        (None, None),
    ],
)
def test_every_spelling_of_a_future_leads_to_the_code_of_the_exchange(text: str | None, expected: str | None) -> None:
    assert find_future(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("ABEVE154 - 15/05/2026", ("ABEVE154", date(2026, 5, 15))),
        ("OC ABEVE154 - 15/05/2026", ("ABEVE154", date(2026, 5, 15))),
        ("ABEVE154", None),
        ("ABEVE154 - 31/02/2026", None),
        (None, None),
    ],
)
def test_an_option_needs_the_code_and_the_maturity(text: str | None, expected: tuple[str, date] | None) -> None:
    assert find_option(text) == expected
