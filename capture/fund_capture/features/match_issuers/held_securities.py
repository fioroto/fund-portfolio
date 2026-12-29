"""What the funds say about the securities whose issuer has to be found."""

import re
from collections import Counter
from collections.abc import Iterable, Sequence
from datetime import date
from typing import NamedTuple

from fund_capture.features.match_issuers.company_files import ISSUER_CODE_LENGTH
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, ImportedMonth

_DEBENTURE_CODE_LENGTH = 6

#: Some ETFs say that a share they lent is a subscription receipt. The code tells it from the real ones.
_SHARES = frozenset({AssetType.STOCK, AssetType.UNIT, AssetType.SUBSCRIPTION_RIGHT})
_SHARE_CODE = re.compile(r".{4}(?:[3-8]|11)")


class HeldDebenture(NamedTuple):
    """A debenture in the portfolio of any fund, with the dates that most of them declare."""

    code: str
    issue_date: date | None
    maturity_date: date | None


class HeldShare(NamedTuple):
    """The company that some funds write next to a share."""

    issuer_code: str
    issuer_cnpj: Cnpj
    fund_count: int


def find_held_debentures(months: Iterable[ImportedMonth]) -> list[HeldDebenture]:
    votes: Counter[HeldDebenture] = Counter()
    last_dates: dict[HeldDebenture, date] = {}
    for month in sorted(months, key=lambda month: month.reference_date):
        for declared, fund_count in month.declarations:
            code = declared.asset_code
            if declared.asset_type is AssetType.DEBENTURE and code and len(code) == _DEBENTURE_CODE_LENGTH:
                debenture = HeldDebenture(code, declared.start_date, declared.maturity_date)
                votes[debenture] += fund_count
                last_dates[debenture] = month.reference_date

    def preference(debenture: HeldDebenture) -> tuple[bool, int, int, date, date]:
        """Both dates first, and then the most common and the latest."""
        return (
            debenture.issue_date is None or debenture.maturity_date is None,
            -votes[debenture],
            -last_dates[debenture].toordinal(),
            debenture.issue_date or date.min,
            debenture.maturity_date or date.min,
        )

    best: dict[str, HeldDebenture] = {}
    for debenture in sorted(votes, key=preference):
        best.setdefault(debenture.code, debenture)
    return list(best.values())


def find_held_shares(months: Iterable[ImportedMonth]) -> Sequence[HeldShare]:
    """The most common first."""
    votes: Counter[tuple[str, Cnpj]] = Counter()
    for month in months:
        for declared, fund_count in month.declarations:
            if (
                declared.asset_type in _SHARES
                and declared.issuer_cnpj
                and declared.asset_code
                and _SHARE_CODE.fullmatch(declared.asset_code)
            ):
                votes[declared.asset_code[:ISSUER_CODE_LENGTH], declared.issuer_cnpj] += fund_count
    ranking = sorted(votes.items(), key=lambda item: (-item[1], item[0]))
    return [HeldShare(issuer_code, cnpj, fund_count) for (issuer_code, cnpj), fund_count in ranking]
