from datetime import date

import pytest

from fund_capture.shared.cvm_catalog import portfolio_files, reference_forms, registration_forms


def test_asks_for_the_closed_months_and_the_two_that_give_context() -> None:
    files = portfolio_files(date(2026, 12, 25))

    assert len(files) == 14
    assert (files[0].name, files[-1].name) == ("cda_fi_202510.zip", "cda_fi_202611.zip")
    assert files[-1].folder == "FI/DOC/CDA/DADOS"


@pytest.mark.parametrize(
    ("today", "expected"),
    [(date(2026, 12, 1), "202611"), (date(2027, 1, 31), "202612"), (date(2027, 3, 31), "202702")],
)
def test_the_newest_month_is_the_last_one_that_ended(today: date, expected: str) -> None:
    assert portfolio_files(today)[-1].period == expected


def test_asks_for_every_yearly_form() -> None:
    today = date(2026, 12, 25)
    registration, reference = registration_forms(today), reference_forms(today)

    assert [file.name for file in registration] == [f"fca_cia_aberta_{year}.zip" for year in range(2010, 2027)]
    assert [file.name for file in reference] == [f"fre_cia_aberta_{year}.zip" for year in range(2018, 2027)]
    assert (registration[0].folder, reference[0].folder) == ("CIA_ABERTA/DOC/FCA/DADOS", "CIA_ABERTA/DOC/FRE/DADOS")


def test_only_the_newest_month_and_the_forms_of_the_year_may_be_missing() -> None:
    today = date(2027, 1, 2)
    files = [*portfolio_files(today), *registration_forms(today), *reference_forms(today)]

    assert [file.name for file in files if file.may_be_missing] == [
        "cda_fi_202612.zip",
        "fca_cia_aberta_2027.zip",
        "fre_cia_aberta_2027.zip",
    ]
