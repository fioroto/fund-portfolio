"""Puts together the line below the name."""

from datetime import date

_MONTHS = (
    "janeiro",
    "fevereiro",
    "março",
    "abril",
    "maio",
    "junho",
    "julho",
    "agosto",
    "setembro",
    "outubro",
    "novembro",
    "dezembro",
)


def join(*parts: str | None) -> str | None:
    """Joins what is known with commas, and starts with a capital letter."""
    text = ", ".join(filter(None, parts))
    return capitalize(text) if text else None


def capitalize(text: str) -> str:
    return text[:1].upper() + text[1:]


def day(value: date) -> str:
    """As people write it: 30/11/2026."""
    return f"{value.day:02}/{value.month:02}/{value.year:04}"


def maturity(value: date | None) -> str | None:
    return None if value is None else f"vence em {day(value)}"


def maturity_month(year: int, month: int) -> str:
    return f"vence em {_MONTHS[month - 1]} de {year}"
