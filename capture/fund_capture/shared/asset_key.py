"""Identifies the same asset across funds and months with a readable text.

Such as ``EQUITY|PETR4`` or ``BOND|210100|2028-09-01``.
"""

import hashlib
import re
from datetime import date
from typing import NewType

from fund_capture.shared.cnpj import Cnpj, parse_cnpj
from fund_capture.shared.plain_text import without_accents

AssetKey = NewType("AssetKey", str)

MAX_LENGTH = 120

REPO = AssetKey("REPO")
CASH = AssetKey("CASH")
RECEIVABLE = AssetKey("RECEIVABLE")
PAYABLE = AssetKey("PAYABLE")
OTHER_LIABILITY = AssetKey("OTHER_LIABILITY")

#: The four above in a single line. No fund declares it: it is what the screen shows.
NET_CASH = AssetKey("NET_CASH")

_SEPARATOR = "|"
_SHORT = "SHORT|"
_FUND = "FUND|"
_FUTURE = "FUTURE|"
_HASH_LENGTH = 32
_FORBIDDEN = re.compile(r"[^\x00-\x7f]|\|")
_DATE = re.compile(r"\d{4}-\d{2}-\d{2}")


def create(prefix: str, *parts: str | None) -> AssetKey:
    """Builds a key from whatever identifies the asset; a long text becomes a hash."""
    value = _SEPARATOR.join([prefix, *(text for text in map(_normalize, parts) if text)])

    # The key of the short position also has to fit, and it is longer.
    if len(value) <= MAX_LENGTH - len(_SHORT):
        return AssetKey(value)
    return AssetKey(f"{prefix}{_SEPARATOR}{hashlib.sha256(value.encode()).hexdigest()[:_HASH_LENGTH].upper()}")


def equity(ticker: str) -> AssetKey:
    return create("EQUITY", ticker)


def bond(selic_code: str, maturity_date: date | None) -> AssetKey:
    return create("BOND", selic_code, date_text(maturity_date))


def debenture(code: str) -> AssetKey:
    return create("DEBENTURE", code)


def fund(cnpj: Cnpj) -> AssetKey:
    return create("FUND", cnpj)


def foreign(ticker: str) -> AssetKey:
    return create("FOREIGN", ticker)


def to_short(key: AssetKey) -> AssetKey:
    """The key of a short position: the same asset, but on the other side of the portfolio."""
    return AssetKey(_SHORT + key)


def is_short(key: AssetKey) -> bool:
    return key.startswith(_SHORT)


def underlying(key: AssetKey) -> AssetKey:
    """The asset behind a short position, or the asset itself."""
    return AssetKey(key.removeprefix(_SHORT))


def is_future(key: AssetKey) -> bool:
    return underlying(key).startswith(_FUTURE)


def held_fund(key: AssetKey) -> Cnpj | None:
    """The fund behind a quota, or None when the asset is not a fund identified by CNPJ."""
    return parse_cnpj(key.removeprefix(_FUND)) if key.startswith(_FUND) else None


def maturity_date(key: AssetKey) -> date | None:
    """The maturity, in the keys that end with it: bonds, options and what is traded abroad with a date."""
    text = key.rpartition(_SEPARATOR)[2]
    try:
        return date.fromisoformat(text) if _DATE.fullmatch(text) else None
    except ValueError:
        return None


def date_text(value: date | None) -> str:
    return "" if value is None else value.isoformat()


def _normalize(text: str | None) -> str:
    """Upper case, no accents, single spaces: funds write the same text in different ways."""
    if not text:
        return ""
    return _FORBIDDEN.sub("?", " ".join(without_accents(text).split())).upper()
