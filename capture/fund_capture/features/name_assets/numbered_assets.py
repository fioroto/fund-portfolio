"""Finds the ticker of what a fund holds abroad and declares only by a number.

A fund declares what it has abroad by ticker and, in the place of the name, by the number that its administrator gives
to it. Months later, only by the number. The name that comes with the number is often cut and sometimes belongs to
another asset: a gold ETF would show "VanEck Agribusiness".
"""

import re
from collections import defaultdict
from collections.abc import Iterable

from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, ImportedMonth

#: A short number, such as 82, stands for many assets.
_NUMBERED_KEY = re.compile(r"FOREIGN\|(?P<number>[0-9]{5,})\|")


def find_tickers(months: Iterable[ImportedMonth]) -> dict[AssetKey, AssetKey]:
    """The key with the ticker, by the key with only the number.

    The fund must have held that ticker itself, because another one may use the number for something else, and what
    counts is the latest month before the number came alone. When the funds disagree about the ticker, nobody knows.
    """
    tickers: defaultdict[tuple[Cnpj, str], set[AssetKey]] = defaultdict(set)
    known: set[tuple[Cnpj, AssetKey]] = set()
    candidates: defaultdict[AssetKey, set[AssetKey]] = defaultdict(set)
    for month in sorted(months, key=lambda month: month.reference_date):
        numbers = _find_numbers(month)
        for portfolio in month.portfolios:
            held: defaultdict[str, set[AssetKey]] = defaultdict(set)
            for holding in portfolio.holdings:
                key = holding.asset_key
                for number in numbers.get(key, ()):
                    held[number].add(key)
                match = _NUMBERED_KEY.match(key)
                if match and (portfolio.cnpj, key) not in known:
                    known.add((portfolio.cnpj, key))
                    candidates[key] |= tickers[portfolio.cnpj, match["number"]]
            for number, keys in held.items():
                tickers[portfolio.cnpj, number] = keys
    return {key: next(iter(found)) for key, found in candidates.items() if len(found) == 1}


def _find_numbers(month: ImportedMonth) -> dict[AssetKey, set[str]]:
    """The numbers that come in the place of the name of each ticker."""
    numbers: defaultdict[AssetKey, set[str]] = defaultdict(set)
    for declared, _ in month.declarations:
        name = declared.declared_name
        if declared.asset_type is AssetType.FOREIGN and declared.asset_code and name and name.isdecimal():
            numbers[declared.asset_key].add(name)
    return numbers
