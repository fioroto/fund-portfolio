"""Chooses how the screen calls a company."""

import re
from collections.abc import Sequence
from functools import lru_cache

from fund_capture.features.name_assets.title_case import to_title_case
from fund_capture.shared.plain_text import without_accents

_SHORTEST_CUT_NAME = 5
_SHORTEST_ABBREVIATED_WORD = 3

#: With fewer letters than this, any word seems to contain the abbreviation.
_SHORTEST_ABBREVIATION = 4
_GLUED_LEGAL_FORM = "SA"
_CACHE_SIZE = 1 << 16

_COURT_PROTECTION = re.compile(r"\s*[-–]?\s*\(?\s*EM RECUPERA[CÇ][AÃ]O JUDICIAL\)?", re.IGNORECASE)
_ABBREVIATED_BANK = re.compile(r"\bBCO\b", re.IGNORECASE)

#: "S.A." or "LTDA" at the end, even when the text stops in the middle of it ("BANCO INBURSA S") or a manager adds a
#: number to it ("COSAN S.A.1"); "S.A." and whatever comes after it; and "S.A." at the start.
_LEGAL_FORM = re.compile(
    r"[\s,\-]*\b(?:S\s*[./]?\s*A\b\.?|S[./]?|S[./]A\.?\d|LTDA\.?(?:\s*-?\s*(?:ME|EPP))?)\s*$"
    r"|\s+S\s*[./]?\s*A\b\.?\s.*$"
    r"|^S\s*[./]?\s*A\b\.?\s+",
    re.IGNORECASE,
)
_DOT_BEFORE_WORD = re.compile(r"\.(?=\w{3})")
_CODE_AND_CLASS = re.compile(r"^[A-Z0-9]{4}(?:ON|PN[A-H]?|UNT?)$", re.IGNORECASE)
_SHARE_CLASS = re.compile(r"^(?P<name>.*?)(?:^|\s+)(?:ON|PN[A-H]?|UNT|DR[NE1-3]|BDR ETF)\b", re.IGNORECASE)


def choose(trade_name: str | None, legal_name: str | None, short_names: Sequence[str] = ()) -> str | None:
    """The name that agrees with the exchange, without what comes after the short name.

    ``trade_name`` is what the company calls itself at CVM, and may be years old. ``legal_name`` is up to date, and
    often long. ``short_names`` are what the exchange calls it, the most common first: up to date, but abbreviated, as
    in "SID NACIONAL".
    """
    if not short_names:
        name = _choose_without_exchange(trade_name, legal_name)
        return None if name is None else to_title_case(name)

    names = [name for name in (trade_name, legal_name) if name is not None]
    for short_name in short_names:
        equal = (name for name in names if _join(name) == _join(short_name))
        similar = (name for name in names if _agrees(short_name, name, names))
        match = next(equal, None) or next(similar, None)
        if match:
            return to_title_case(_cut_after(short_name, without_legal_form(match)))
    return to_title_case(without_legal_form(short_names[0]))


@lru_cache(_CACHE_SIZE)
def without_legal_form(name: str) -> str:
    """Turns "BCO DAYCOVAL S/A" into "BANCO DAYCOVAL"."""
    name = _ABBREVIATED_BANK.sub("BANCO", _COURT_PROTECTION.sub("", name)).strip()
    return _LEGAL_FORM.sub("", name).strip(" -,.")


@lru_cache(_CACHE_SIZE)
def to_key(name: str) -> str:
    """What two spellings of the same name have in common."""
    return "".join("CIA" if word == "COMPANHIA" else word for word in _words(without_legal_form(name)))


@lru_cache(_CACHE_SIZE)
def from_share_name(share_name: str) -> str | None:
    """The short name of the company in the name of its share.

    "PETROBRAS PN EDJ N2" is that name, the class of the share and the tier of the market. "ALLDON" is only the code
    of the company and the class.
    """
    if _CODE_AND_CLASS.match(share_name):
        return None
    match = _SHARE_CLASS.match(share_name)
    return (match["name"] if match else share_name).strip() or None


def _choose_without_exchange(trade_name: str | None, legal_name: str | None) -> str | None:
    """Without the exchange, the trade name is only good when it shortens the legal one."""
    trade = None if trade_name is None else without_legal_form(trade_name)
    legal = None if legal_name is None else without_legal_form(legal_name)
    if legal is None or trade is None:
        return trade if legal is None else legal
    trade_words, legal_words = _words(trade), _words(legal)
    shortens = (
        len(trade) < len(legal)
        and bool(trade_words)
        and (
            "".join(trade_words) in "".join(legal_words)
            or all(any(other.startswith(word) for other in legal_words) for word in trade_words)
        )
    )
    return trade if shortens else legal


def _agrees(short_name: str, name: str, names: Sequence[str]) -> bool:
    """Whether the short name and the full one are the same company.

    Each word of the short name shortens a word of the full name, or is made of the initials of one of the names:
    "P.ACUCAR-CBD" agrees with "PÃO DE AÇÚCAR", whose legal name is "CIA BRASILEIRA DE DISTRIBUIÇÃO". When the exchange
    is the one that says more ("INDS ROMI"), the full name has to be inside the short one.
    """
    words = _words(without_legal_form(name))
    short_words = _without_trailing_sa(_words(short_name))
    if not words or not short_words:
        return False
    return (
        "".join(short_words) in "".join(words)
        or all(
            any(_shortens(short_word, word) for word in words) or any(_initials(other) == short_word for other in names)
            for short_word in short_words
        )
        or all(word in short_words for word in words)
    )


def _shortens(short_word: str, word: str) -> bool:
    """As "SID" shortens "SIDERURGICA", "EQTL" "EQUATORIAL" and "PETRORECSA" "PETRORECONCAVO"."""
    return (
        word.startswith(short_word)
        or (len(word) >= _SHORTEST_ABBREVIATED_WORD and short_word.startswith(word))
        or (
            len(short_word) >= _SHORTEST_CUT_NAME + len(_GLUED_LEGAL_FORM)
            and short_word.endswith(_GLUED_LEGAL_FORM)
            and word.startswith(short_word.removesuffix(_GLUED_LEGAL_FORM))
        )
        or (len(short_word) >= _SHORTEST_ABBREVIATION and short_word[0] == word[0] and _has_in_order(word, short_word))
    )


def _has_in_order(word: str, letters: str) -> bool:
    remaining = iter(word)
    return all(letter in remaining for letter in letters)


def _initials(name: str) -> str:
    """Turns "CIA BRASILEIRA DE DISTRIBUIÇÃO" into "CBD"."""
    return "".join(word[0] for word in _words(without_legal_form(name)) if len(word) >= _SHORTEST_ABBREVIATED_WORD)


def _cut_after(short_name: str, name: str) -> str:
    """Turns "VAMOS LOCAÇÃO DE CAMINHÕES, MÁQUINAS E EQUIPAMENTOS" into "VAMOS": the exchange stops there."""
    parts = [part for part in name.split(" ") if part]
    words = ["".join(_words(part)) for part in parts]
    ends = [_find_end(short_word, words) for short_word in _without_trailing_sa(_words(short_name))]
    known_ends = [end for end in ends if end is not None]
    if not ends or len(known_ends) < len(ends):
        return name
    cut = " ".join(parts[: max(known_ends) + 1]).strip(" -,.")
    return cut if sum(letter.isalpha() or letter.isdecimal() for letter in cut) >= _SHORTEST_CUT_NAME else name


def _find_end(short_word: str, words: Sequence[str]) -> int | None:
    """The word in which a short word ends. "BBSEGURIDADE" starts in "BB" and ends in "SEGURIDADE"."""
    for start in range(len(words)):
        rest = short_word
        for index in range(start, len(words)):
            word = words[index]
            if not word:
                continue
            if word.startswith(rest):
                return index
            if not rest.startswith(word):
                break
            rest = rest[len(word) :]
    return None


def _join(name: str) -> str:
    return "".join(_words(name)).removesuffix(_GLUED_LEGAL_FORM)


def _without_trailing_sa(words: list[str]) -> list[str]:
    return words[:-1] if words[-1:] == [_GLUED_LEGAL_FORM] else words


def _words(name: str) -> list[str]:
    """The words in capital letters, without accents and punctuation.

    "S.A." and "S/A" become "SA", and "C&A" becomes "CEA".
    """
    separated = _DOT_BEFORE_WORD.sub(". ", without_accents(name.upper())).replace("-", " ").replace("&", "E")
    letters = "".join(letter for letter in separated if letter == " " or (letter.isascii() and letter.isalnum()))
    return ["BANCO" if word == "BCO" else word for word in letters.split()]
