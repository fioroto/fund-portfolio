"""A real excerpt of the portfolios of November 2026, zipped like the file of CVM. Each test changes what it needs."""

import io
import zipfile
from datetime import date
from decimal import Decimal
from pathlib import Path
from typing import Self

from fund_capture.shared.cnpj import Cnpj

BOVA11 = Cnpj("10406511000161")
IVVB11 = Cnpj("19909560000191")
SHORT_TREASURY_ETF = Cnpj("62390395000133")
DEBENTURE_ETF = Cnpj("59172415000195")
FEEDER_FUND = Cnpj("13143665000104")
MASTER_FUND = Cnpj("20485420000112")

_FOLDER = Path(__file__).parents[1] / "excerpts" / "cda_fi_202611"
_ORIGINAL_MONTH = date(2026, 11, 30)


class CdaExcerpt:
    def __init__(self) -> None:
        self._files = {
            path.name.removesuffix("_202611.csv"): path.read_bytes().decode("latin-1")
            for path in sorted(_FOLDER.iterdir())
        }
        self._month = _ORIGINAL_MONTH

    def replace(self, old: str, new: str) -> Self:
        """Changes a text in every file. Fails when the text is not there, so that no test passes by accident."""
        assert any(old in content for content in self._files.values())
        self._files = {name: content.replace(old, new) for name, content in self._files.items()}
        return self

    def add_line(self, file: str, line: str) -> Self:
        """``file`` is like ``cda_fi_BLC_4``, and is created with ``line`` as the header when it does not exist."""
        self._files[file] = f"{self._files.get(file, '')}{line}\r\n"
        return self

    def remove_fund(self, cnpj: Cnpj) -> Self:
        """Removes every line of a fund, as when it did not deliver."""
        formatted = f"{cnpj[:2]}.{cnpj[2:5]}.{cnpj[5:8]}/{cnpj[8:12]}-{cnpj[12:]}"
        for name, content in self._files.items():
            lines = content.split("\r\n")
            self._files[name] = "\r\n".join(line for line in lines if line.split(";")[1:2] != [formatted])
        return self

    def remove_file(self, file: str) -> Self:
        del self._files[file]
        return self

    def move_to(self, month: date) -> Self:
        """The same assets in another month. The net asset values get other cents: no fund repeats its own."""
        self._month = month
        return self

    def to_zip(self) -> bytes:
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, "w") as archive:
            for name, content in self._files.items():
                text = content if self._month == _ORIGINAL_MONTH else self._move(content)
                archive.writestr(f"{name}_{self._month:%Y%m}.csv", text.encode("latin-1"))
        return stream.getvalue()

    def _move(self, content: str) -> str:
        months = (self._month.year - _ORIGINAL_MONTH.year) * 12 + self._month.month - _ORIGINAL_MONTH.month
        content = content.replace(str(_ORIGINAL_MONTH), str(self._month))
        header, *rows = (row.split(";") for row in content.split("\r\n"))
        if "VL_PATRIM_LIQ" in header:
            column = header.index("VL_PATRIM_LIQ")
            for row in rows:
                if len(row) > column:
                    row[column] = str(Decimal(row[column]) + months * Decimal("0.01"))
        return "\r\n".join(";".join(row) for row in (header, *rows))
