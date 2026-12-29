from datetime import date

import pytest

from fund_capture.shared.months import end_of_month


@pytest.mark.parametrize(
    ("day", "months_later", "expected"),
    [
        (date(2026, 11, 15), 0, date(2026, 11, 30)),
        (date(2026, 11, 30), 1, date(2026, 12, 31)),
        (date(2026, 12, 31), 2, date(2027, 2, 28)),
        (date(2027, 1, 1), -1, date(2026, 12, 31)),
        (date(2024, 3, 31), -1, date(2024, 2, 29)),
        (date(2026, 11, 30), -14, date(2025, 9, 30)),
    ],
)
def test_counts_months_by_their_last_day(day: date, months_later: int, expected: date) -> None:
    assert end_of_month(day, months_later) == expected
