"""Portfolios are of the last day of a month."""

import calendar
from datetime import date


def end_of_month(day: date, months_later: int = 0) -> date:
    """The last day of the month that comes so many months after the one of ``day``, or before it."""
    year, month = divmod(day.year * 12 + day.month - 1 + months_later, 12)
    return date(year, month + 1, calendar.monthrange(year, month + 1)[1])
