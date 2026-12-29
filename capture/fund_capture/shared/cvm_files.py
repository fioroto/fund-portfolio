"""The files of CVM: zips of CSV files in Latin-1, with semicolons, no quoting and a dot as decimal separator.

Anything outside that format ends in InvalidFileError, so the whole file is refused.
"""

import io
import re
import zipfile
import zlib
from collections.abc import Iterator
from contextlib import contextmanager
from datetime import date
from decimal import Decimal, InvalidOperation
from pathlib import Path
from typing import IO

_MAX_MALFORMED_LINES_PER_THOUSAND = 10
_DATE = re.compile(r"\d{4}-\d{2}-\d{2}")
_PERIOD = re.compile(r"_\d{4,6}\.csv$", re.IGNORECASE)

Row = list[str]


class InvalidFileError(Exception):
    """The content of a file is not what CVM publishes, so nothing in it can be trusted."""


class CvmCsv:
    """One CSV file, line by line."""

    def __init__(self, content: IO[bytes], name: str) -> None:
        self.name = name
        self._lines = io.TextIOWrapper(content, encoding="latin-1", newline="\n")
        self._header = self._lines.readline().rstrip("\r\n").split(";")
        self._line_number = 1
        if len(self._header) < 2:
            raise InvalidFileError(f"{name} is not a CSV file with semicolons.")

    def column(self, name: str) -> int:
        """The position of a column that the file must have."""
        try:
            return self._header.index(name)
        except ValueError:
            raise InvalidFileError(f"{self.name} does not have the column {name}.") from None

    def rows(self) -> Iterator[Row]:
        """Every line that has the right number of columns.

        A stray line with another number is skipped, because the sum of weights exposes the fund it belongs to; many
        of them mean that the format changed.
        """
        width, malformed = len(self._header), 0
        for line in self._lines:
            self._line_number += 1
            row = line.rstrip("\r\n").split(";")
            if len(row) == width:
                yield row
            elif row != [""]:
                malformed += 1
        if malformed * 1000 > self._line_number * _MAX_MALFORMED_LINES_PER_THOUSAND:
            raise InvalidFileError(f"{self.name} has {malformed} lines with the wrong number of columns.")

    def decimal(self, row: Row, column: int) -> Decimal | None:
        text = row[column].strip(" ")
        if not text:
            return None
        try:
            value = Decimal(text)
        except InvalidOperation:
            raise self._unreadable(row, column, "a number") from None
        if not value.is_finite():
            raise self._unreadable(row, column, "a number")
        return value

    def date(self, row: Row, column: int) -> date | None:
        text = clean(row[column])
        if not text:
            return None
        try:
            if _DATE.fullmatch(text):
                return date.fromisoformat(text)
        except ValueError:
            pass
        raise self._unreadable(row, column, "a date")

    def _unreadable(self, row: Row, column: int, expected: str) -> InvalidFileError:
        return InvalidFileError(
            f"{self.name}, line {self._line_number}, column {self._header[column]}: '{row[column]}' is not {expected}."
        )


class CvmZip:
    """A zip of CVM: one CSV for each subject, with the period at the end of the name.

    As in ``cda_fi_BLC_1_202611.csv`` and ``fca_cia_aberta_geral_2026.csv``.
    """

    def __init__(self, content: zipfile.ZipFile) -> None:
        self._content = content
        self._entries = {_PERIOD.sub("", Path(name).name): name for name in reversed(content.namelist())}

    def has(self, name: str) -> bool:
        return name in self._entries

    def open_csv(self, name: str) -> CvmCsv:
        """Opens the file with this name, which goes without the period, such as ``cda_fi_BLC_1``."""
        if name not in self._entries:
            raise InvalidFileError(f"The zip does not have {name}.")
        entry = self._entries[name]
        return CvmCsv(self._content.open(entry), Path(entry).name)


@contextmanager
def open_zip(path: Path) -> Iterator[CvmZip]:
    """Opens a zip of CVM. Any damage, even one found only while reading, ends in InvalidFileError."""
    try:
        # In memory, because what was opened inside a zip keeps it open for a while, and Windows does not move or delete a
        # file that is open.
        with zipfile.ZipFile(io.BytesIO(path.read_bytes())) as content:
            yield CvmZip(content)
    except (zipfile.BadZipFile, zlib.error, EOFError) as error:
        raise InvalidFileError(f"{path.name} is damaged or is not a zip: {error}") from error


def clean(text: str) -> str:
    """The text without spaces around it and with single spaces inside."""
    return " ".join(text.split()) if " " in text or "\t" in text else text
