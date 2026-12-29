import io
import zipfile
from datetime import date
from decimal import Decimal
from pathlib import Path

import pytest

from fund_capture.shared.cvm_files import CvmCsv, InvalidFileError, clean, open_zip


def open_csv(*lines: str) -> CvmCsv:
    return CvmCsv(io.BytesIO("\r\n".join(lines).encode("latin-1")), "test.csv")


def write_zip(path: Path, compression: int = zipfile.ZIP_DEFLATED, **files: str) -> Path:
    with zipfile.ZipFile(path, "w", compression) as archive:
        for name, content in files.items():
            archive.writestr(f"{name}.csv", content.encode("latin-1"))
    return path


def test_reads_the_format_that_cvm_publishes() -> None:
    csv = open_csv("DENOM_SOCIAL;VL_MERC_POS_FINAL;DT_VENC", 'AÇÕES  "PETROBRAS" ;-1234.56;2028-09-01', "NO VALUE;;")
    name, value, maturity = (csv.column(column) for column in ("DENOM_SOCIAL", "VL_MERC_POS_FINAL", "DT_VENC"))
    rows = csv.rows()

    row = next(rows)
    assert clean(row[name]) == 'AÇÕES "PETROBRAS"'
    assert (csv.decimal(row, value), csv.date(row, maturity)) == (Decimal("-1234.56"), date(2028, 9, 1))

    row = next(rows)
    assert (csv.decimal(row, value), csv.date(row, maturity)) == (None, None)
    assert next(rows, None) is None


def test_refuses_a_file_without_an_expected_column() -> None:
    with pytest.raises(InvalidFileError, match="VL_MERC_POS_FINAL"):
        open_csv("DENOM_SOCIAL;VL_MERC", "FUNDO;1").column("VL_MERC_POS_FINAL")


def test_refuses_a_web_page_in_place_of_the_file() -> None:
    with pytest.raises(InvalidFileError, match="is not a CSV file"):
        open_csv("<!DOCTYPE html>", "<html><body>Em manutenção</body></html>")


@pytest.mark.parametrize("number", ["1.234,56", "1,5", "NaN", "Infinity", "-", "R$ 10"])
def test_refuses_a_number_in_another_format(number: str) -> None:
    csv = open_csv("VL;DT", "1;", f"{number};")
    *_, row = csv.rows()

    with pytest.raises(InvalidFileError, match=r"test\.csv, line 3, column VL: '.*' is not a number"):
        csv.decimal(row, 0)


@pytest.mark.parametrize("text", ["01/09/2028", "2028-02-30", "20280901", "2028-W10-1"])
def test_refuses_a_date_in_another_format(text: str) -> None:
    csv = open_csv("VL;DT", f"1;{text}")
    (row,) = csv.rows()

    with pytest.raises(InvalidFileError, match=r"column DT: '.*' is not a date"):
        csv.date(row, 1)


def test_skips_a_stray_broken_line() -> None:
    csv = open_csv("VL;DS", *(f"{number};x" for number in range(1, 501)), "broken;line;here", "501;x", "")

    assert sum(csv.decimal(row, 0) or 0 for row in csv.rows()) == 501 * 502 / 2


def test_refuses_a_file_with_many_broken_lines() -> None:
    with pytest.raises(InvalidFileError, match="1 lines with the wrong number of columns"):
        list(open_csv("VL;DS", "1;x", "2;x;y", "3;x").rows())


def test_finds_each_file_of_a_zip_without_the_period(tmp_path: Path) -> None:
    path = write_zip(tmp_path / "month.zip", cda_fi_BLC_1_202611="A;B\r\n1;2\r\n", fca_cia_aberta_geral_2026="C;D\r\n")

    with open_zip(path) as files:
        assert list(files.open_csv("cda_fi_BLC_1").rows()) == [["1", "2"]]
        assert files.has("fca_cia_aberta_geral")
        assert not files.has("cda_fi_BLC_2")
        with pytest.raises(InvalidFileError, match="does not have cda_fi_BLC_2"):
            files.open_csv("cda_fi_BLC_2")


@pytest.mark.parametrize("compression", [zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED])
def test_refuses_a_zip_whose_content_was_damaged(tmp_path: Path, compression: int) -> None:
    lines = "".join(f"{number};x\r\n" for number in range(10_000))
    path = write_zip(tmp_path / "month.zip", compression, cda_fi_PL_202611="VL;DS\r\n" + lines)
    content = bytearray(path.read_bytes())
    middle = len(content) // 2
    content[middle : middle + 8] = bytes(8)
    path.write_bytes(content)

    with pytest.raises(InvalidFileError, match=r"month\.zip is damaged"), open_zip(path) as files:
        list(files.open_csv("cda_fi_PL").rows())
