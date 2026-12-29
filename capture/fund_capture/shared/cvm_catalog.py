"""Which files CVM should have on a given day."""

from datetime import date
from typing import NamedTuple

from fund_capture.shared.months import end_of_month

#: CVM rebuilds the portfolios of the last twelve months, because hidden positions open with time.
MONTHS = 12

#: A month is only judged next to the two before it: they tell who is late, and who delivered the same portfolio twice.
EARLIER_MONTHS = 2

#: Old registration forms still name the issuers of debentures that have not matured.
_FIRST_REGISTRATION_FORM = 2010
_FIRST_REFERENCE_FORM = 2018


class SourceFile(NamedTuple):
    folder: str
    name: str

    #: The month or year that it covers, as 202611 or 2026. Empty when there is a single file.
    period: str = ""

    #: Whether CVM may not have created it yet.
    may_be_missing: bool = False


def portfolio_files(today: date) -> list[SourceFile]:
    """The portfolios of each month (CDA), from the oldest to the newest."""
    return [
        portfolio_file(end_of_month(today, -age), may_be_missing=age == 1)
        for age in range(MONTHS + EARLIER_MONTHS, 0, -1)
    ]


def portfolio_file(month: date, *, may_be_missing: bool = False) -> SourceFile:
    period = f"{month:%Y%m}"
    return SourceFile("FI/DOC/CDA/DADOS", f"cda_fi_{period}.zip", period, may_be_missing)


def company_register() -> SourceFile:
    """The list of public companies."""
    return SourceFile("CIA_ABERTA/CAD/DADOS", "cad_cia_aberta.csv")


def registration_forms(today: date) -> list[SourceFile]:
    """The stock codes and the sector of each company (FCA), from the oldest to the newest year."""
    return _yearly_forms("FCA", _FIRST_REGISTRATION_FORM, today.year)


def reference_forms(today: date) -> list[SourceFile]:
    """The debentures of each company (FRE), from the oldest to the newest year."""
    return _yearly_forms("FRE", _FIRST_REFERENCE_FORM, today.year)


def _yearly_forms(form: str, first_year: int, last_year: int) -> list[SourceFile]:
    return [
        SourceFile(
            f"CIA_ABERTA/DOC/{form}/DADOS",
            f"{form.lower()}_cia_aberta_{year}.zip",
            str(year),
            may_be_missing=year == last_year,
        )
        for year in range(first_year, last_year + 1)
    ]
