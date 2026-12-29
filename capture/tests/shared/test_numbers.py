from decimal import Decimal

import pytest

from fund_capture.shared.numbers import round_half_up


@pytest.mark.parametrize(
    ("value", "expected"),
    [("0.125", "0.13"), ("0.135", "0.14"), ("-0.125", "-0.13"), ("0.1249", "0.12"), ("7", "7"), ("1.5", "1.5")],
)
def test_rounds_half_away_from_zero_as_people_do(value: str, expected: str) -> None:
    assert str(round_half_up(Decimal(value), 2)) == expected
