"""Writes the rate of a deposit or of a credit: "DI + 1,40% a.a."."""

from decimal import Decimal

from fund_capture.shared.numbers import round_half_up

_WHOLE_INDEX = Decimal(100)

#: Some managers file prices in the columns of rates. A wrong rate on the screen is worse than none.
_HIGHEST_CREDIBLE_RATE = 30
_LOWEST_CREDIBLE_PERCENTAGE = 50
_HIGHEST_CREDIBLE_PERCENTAGE = 200

#: The indexes of CVM, with the article that goes with each one.
_INDEXES = {
    "DI1": ("DI", "do"),
    "SEL": ("Selic", "da"),
    "IAP": ("IPCA", "do"),
    "INP": ("INPC", "do"),
    "IPC": ("IPC", "do"),
    "IGM": ("IGP-M", "do"),
    "DOL": ("Dólar", "do"),
    "TR": ("TR", "da"),
}


def describe(
    index_code: str | None, percentage: Decimal | None, spread: Decimal | None, fixed_rate: Decimal | None
) -> str | None:
    if fixed_rate is not None:
        return _yearly(fixed_rate) if 0 < fixed_rate <= _HIGHEST_CREDIBLE_RATE else None
    if index_code not in _INDEXES:
        return None
    name, article = _INDEXES[index_code]

    # The percentage of the index comes twice from some managers.
    share = _WHOLE_INDEX if percentage is None else percentage
    rate = Decimal(0) if spread is None or spread == share else round(spread, 2)
    if not _LOWEST_CREDIBLE_PERCENTAGE <= share <= _HIGHEST_CREDIBLE_PERCENTAGE:
        return None
    if not 0 <= rate <= _HIGHEST_CREDIBLE_RATE:
        return None

    if share != _WHOLE_INDEX:
        text = f"{_percentage(share)} {article} {name}"
    elif index_code == "DI1" and not rate:
        text = "100% do DI"
    else:
        text = name
    return f"{text} + {_yearly(rate)}" if rate else text


def _yearly(rate: Decimal) -> str:
    return f"{round_half_up(rate, 2):.2f}% a.a.".replace(".", ",", 1)


def _percentage(share: Decimal) -> str:
    text = f"{round_half_up(share, 2):.2f}".rstrip("0").rstrip(".")
    return f"{text}%".replace(".", ",")
