"""Reads what managers type when an asset has no code."""

import re
from datetime import date

from fund_capture.features.name_assets.company_name import without_legal_form
from fund_capture.features.name_assets.title_case import to_title_case

_CODE_AROUND = re.compile(r"^(?P<code>.+?) - (?P<name>.+) - (?P=code)$", re.IGNORECASE)

#: The word "AÇÕES" before or after the name. In some files, the letters with accents became blanks or question marks.
_SHARE_LABEL = re.compile(
    r"^(?:A(?:[CÇ][OÕ]|\?\?| )ES|A[CÇ][AÃ]O(?: [OP]N)?) - | A(?:[CÇ][OÕ]|\?\?| )ES$", re.IGNORECASE
)
_DATE = re.compile(r"\b(?P<day>\d{2})/(?P<month>\d{2})/(?P<year>\d{4})\b")


def to_name(text: str) -> str:
    """Turns "9PSA C - PARSAN S.A - 9PSA C" into "Parsan", and "AÇÕES - BRAVEO S.A." into "Braveo"."""
    name = without_legal_form(_SHARE_LABEL.sub("", _CODE_AROUND.sub(r"\g<name>", text.strip())))
    return to_title_case(name or text)


def find_date(text: str | None) -> date | None:
    """The date at the end of "DEBENTURES / ISIN: BRLIGTDBS0L2 / 15/12/2037"."""
    match = _DATE.search(text) if text else None
    if match is None:
        return None
    try:
        return date(int(match["year"]), int(match["month"]), int(match["day"]))
    except ValueError:
        return None
