"""The number that identifies a Brazilian company or fund, kept as text without punctuation.

It is never a number: since July 2026 the first twelve positions may hold letters.
"""

import re
from functools import lru_cache
from typing import NewType

Cnpj = NewType("Cnpj", str)

_PUNCTUATION = str.maketrans("", "", "./- ")
_FORMAT = re.compile(r"[0-9A-Za-z]{12}[0-9]{2}")


@lru_cache(maxsize=1 << 18)
def parse_cnpj(text: str | None) -> Cnpj | None:
    """The CNPJ in any of the ways that people write it, or None when the text is something else."""
    if text is None:
        return None
    value = text.translate(_PUNCTUATION)
    return Cnpj(value.upper()) if _FORMAT.fullmatch(value) else None
