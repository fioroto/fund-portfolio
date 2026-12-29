"""Everything the funds say about the same thing. They disagree, so each field goes to the vote."""

from collections.abc import Callable, Hashable, Iterable
from datetime import date
from functools import cached_property
from typing import NamedTuple, TypeVar

from fund_capture.shared.model import AssetType, Declaration

_Value = TypeVar("_Value", bound=Hashable)
_Read = Callable[[Declaration], _Value | None]


class Statement(NamedTuple):
    """What some funds say about an asset, word for word."""

    declared: Declaration

    #: The last month in which one of them said so.
    last_reference_date: date

    #: How many said so, added over the months.
    fund_count: int


class _Votes(NamedTuple):
    fund_count: int
    last_reference_date: date


class Declarations:
    def __init__(self, statements: Iterable[Statement] = ()) -> None:
        self._statements = tuple(statements)

    @cached_property
    def fund_count(self) -> int:
        return sum(statement.fund_count for statement in self._statements)

    @cached_property
    def last_reference_date(self) -> date:
        return max((statement.last_reference_date for statement in self._statements), default=date.min)

    @cached_property
    def type(self) -> AssetType:
        return self.most_common(lambda declared: declared.asset_type) or AssetType.OTHER

    def latest(self, read: _Read[str]) -> str | None:
        """The text in use in the latest month that has one.

        Names change, and the old one stays the most common for a while.
        """
        return next(iter(self.latest_with_rivals(read)), None)

    def latest_with_rivals(self, read: _Read[str]) -> list[str]:
        """The text in use in the latest month, and then the others of that month with at least half of its votes.

        While a name changes, the managers split between the old and the new.
        """
        votes = self._count(read)
        if not votes:
            return []
        ranking = sorted(
            votes, key=lambda text: (-votes[text].last_reference_date.toordinal(), *_preference(votes[text], text))
        )
        winner = votes[ranking[0]]
        return [
            text
            for text in ranking
            if votes[text].last_reference_date == winner.last_reference_date
            and votes[text].fund_count >= winner.fund_count // 2
        ]

    def most_common(self, read: _Read[_Value]) -> _Value | None:
        """What most funds gave, counting all the months. Between two that are as common, the shorter text."""
        votes = self._count(read)
        return min(votes, key=lambda value: _preference(votes[value], str(value))) if votes else None

    def _count(self, read: _Read[_Value]) -> dict[_Value, _Votes]:
        votes: dict[_Value, _Votes] = {}
        for declared, last_reference_date, fund_count in self._statements:
            value = read(declared)
            if value is None or value == "":
                continue
            current = votes.get(value)
            votes[value] = (
                _Votes(current.fund_count + fund_count, max(current.last_reference_date, last_reference_date))
                if current
                else _Votes(fund_count, last_reference_date)
            )
        return votes


def _preference(votes: _Votes, text: str) -> tuple[int, int, str]:
    return -votes.fund_count, len(text), text
