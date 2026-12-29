"""The code of the exchange for futures and options.

Each manager writes the same contract in a different way: "DI1FUTF28", "FUT DI1/F28", "DI FUTURO BMF - 03/01/2028".
"""

import re
from datetime import date, datetime

#: The letter of each month, from January to December.
_MONTH_LETTERS = "FGHJKMNQUVXZ"

_UNDERLYINGS_BY_NAME = {
    "DI": "DI1",
    "DAP": "DAP",
    "CUPOM IPCA": "DAP",
    "DOL": "DOL",
    "WDO": "WDO",
    "MINI DOLAR": "WDO",
    "IND": "IND",
    "MINI IBOVESP": "WIN",
    "BGI": "BGI",
    "CCM": "CCM",
}

#: "IBRX50" is an index, and not a contract that matures in November 2050. The year does not tell: DAPQ60 exists.
_FUTURE_WITH_CODE = re.compile(
    r"(?<![A-Z0-9])(?!IBRX50)(?P<underlying>[A-Z][A-Z0-9]{2,4}?)(?:FUT|F|/|-)?(?P<month>[FGHJKMNQUVXZ]\d{2})(?![A-Z0-9])"
)
_FUTURE_WITH_DATE = re.compile(
    r"^(?P<name>.+?)(?: FUTURO)?(?: BMF| BM&F)? - (?P<date>\d{2}/\d{2}/\d{4})$", re.IGNORECASE
)
_OPTION_WITH_DATE = re.compile(
    r"^(?:O[CV] )?(?P<code>[A-Z][A-Z0-9]{3}[A-X]\d{1,4}(?:[A-Z]+\d*)?) - (?P<date>\d{2}/\d{2}/\d{4})$"
)


def find_future(text: str | None) -> str | None:
    """DI1F28: what is traded, and the month of the maturity."""
    if text is None:
        return None
    if coded := _FUTURE_WITH_CODE.search(text):
        return coded["underlying"] + coded["month"]
    dated = _FUTURE_WITH_DATE.match(text)
    if dated is None:
        return None
    underlying = _UNDERLYINGS_BY_NAME.get(dated["name"].upper())
    maturity = _parse_date(dated["date"])
    if underlying is None or maturity is None:
        return None
    return f"{underlying}{_MONTH_LETTERS[maturity.month - 1]}{maturity:%y}"


def find_option(text: str | None) -> tuple[str, date] | None:
    """The code and the maturity in "ABEVE154 - 15/05/2026": the exchange uses the same code again in other years."""
    match = _OPTION_WITH_DATE.match(text) if text else None
    maturity = _parse_date(match["date"]) if match else None
    return (match["code"], maturity) if match and maturity else None


def _parse_date(text: str) -> date | None:
    try:
        return datetime.strptime(text, "%d/%m/%Y").date()  # noqa: DTZ007 - it has no time
    except ValueError:
        return None
