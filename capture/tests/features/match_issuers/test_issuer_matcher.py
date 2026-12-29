from collections.abc import Sequence
from datetime import date, timedelta
from pathlib import Path

import pytest

from fund_capture.features.match_issuers.company_files import (
    Company,
    CompanyFile,
    IssuedSecurity,
    read_reference_forms,
    read_register,
    read_registration_forms,
)
from fund_capture.features.match_issuers.held_securities import HeldDebenture, HeldShare
from fund_capture.features.match_issuers.issuer_matcher import match_codes
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Issuer
from tests.support import company_excerpt

ISSUE_DATE = date(2025, 7, 15)
MATURITY_DATE = date(2030, 7, 15)

#: Number of the company, its name, issue date, maturity date and last digit of the number of the issue.
Terms = tuple[int, str | None, date, date, int]


def company_id(number: int) -> Cnpj:
    return Cnpj(f"{number:014}")


def match_terms(terms: Sequence[Terms], *debentures: HeldDebenture) -> list[Issuer]:
    file = CompanyFile(
        companies=list(dict.fromkeys(Company(company_id(number), name) for number, name, *_ in terms)),
        securities=[
            IssuedSecurity(company_id(number), (), issue_date, maturity_date, (digit,))
            for number, _, issue_date, maturity_date, digit in terms
        ],
    )
    return match_codes([file], debentures, [])


def codes_of(issuers: Sequence[Issuer]) -> list[str]:
    return [issuer.issuer_code for issuer in issuers]


def test_finds_the_companies_of_the_real_excerpt(tmp_path: Path) -> None:
    files = []
    for name, reader, content in (
        ("register", read_register, company_excerpt.register()),
        ("registration", read_registration_forms, company_excerpt.registration_forms()),
        ("reference", read_reference_forms, company_excerpt.reference_forms()),
    ):
        (tmp_path / name).write_bytes(content)
        files.append(reader(tmp_path / name))

    issuers = match_codes(
        files,
        [
            HeldDebenture("RENTA5", date(2023, 8, 11), date(2033, 8, 11)),
            HeldDebenture("CVRDA6", date(1997, 7, 8), None),
            HeldDebenture("PFOR16", ISSUE_DATE, MATURITY_DATE),
            HeldDebenture("PFOR26", ISSUE_DATE, date(2032, 7, 15)),
            HeldDebenture("BTGH18", date(2024, 12, 10), date(2029, 12, 10)),
        ],
        [HeldShare("BPAC", Cnpj("30306294000145"), 8)],
    )

    # By the code of the share, by the code of the debenture, by what the ETFs write, and by the terms.
    found = {issuer.issuer_code: (issuer.legal_name, issuer.trade_name, issuer.is_declared) for issuer in issuers}
    assert found["RENT"] == ("Localiza Rent a Car S.A.", "LOCALIZA RENT A CAR", True)
    assert found["CVRD"] == ("VALE S.A.", "VALE", True)
    assert found["BPAC"] == ("BCO BTG PACTUAL S.A.", "BANCO UBS PACTUAL S/A", True)
    assert found["PFOR"] == ("PRIO Forte S.A.", "PRIO FORTE S.A.", False)
    assert "BTGH" not in found


def test_the_newest_file_wins() -> None:
    older = CompanyFile(
        companies=[Company(company_id(1), "OLD NAME", "TRADE", "Bancos")],
        codes=[("ABCD", company_id(2)), ("EFGH", company_id(1))],
    )
    newer = CompanyFile(companies=[Company(company_id(1), "NEW NAME")], codes=[("ABCD", company_id(1))])

    issuers = match_codes([older, newer], [], [])

    assert Issuer("ABCD", company_id(1), "TRADE", "NEW NAME", "Bancos", is_declared=True) in issuers


def test_what_the_funds_write_only_fills_what_the_company_did_not_declare() -> None:
    file = CompanyFile(
        companies=[
            Company(company_id(1), "CYRELA"),
            Company(company_id(2), "URANET"),
            Company(company_id(3), "MARFRIG"),
        ],
        codes=[("CYRE", company_id(1))],
    )
    shares = [
        HeldShare("CYRE", company_id(2), 17),
        HeldShare("MBRF", company_id(3), 9),
        HeldShare("MELI", company_id(9), 5),
        HeldShare("MBRF", company_id(2), 1),
    ]

    issuers = match_codes([file], [], shares)

    # Nobody registered the CNPJ that a fund wrote for MELI.
    assert [(issuer.issuer_code, issuer.cnpj) for issuer in issuers] == [
        ("CYRE", company_id(1)),
        ("MBRF", company_id(3)),
    ]


def test_a_code_in_a_free_text_counts_only_when_some_fund_holds_that_debenture() -> None:
    file = CompanyFile(securities=[IssuedSecurity(company_id(1), ("CVRDA6", "PLANO2"), None, None, ())])

    issuers = match_codes([file], [HeldDebenture("CVRDB6", None, None), HeldDebenture("CVRDA6", None, None)], [])

    assert codes_of(issuers) == ["CVRD"]


@pytest.mark.parametrize(
    ("code", "company", "expected"),
    [
        ("PFOR16", "PRIO FORTE S.A.", True),
        ("AALM11", "AURA ALMAS MINERAÇÃO S.A.", True),
        ("TSSA11", "TRAVESSIA SECURITIZADORA S.A", True),
        ("COLN11", "RODOVIAS DAS COLINAS S.A.", True),
        ("SNGO11", "SANEAMENTO DE GOIAS SA", True),
        ("PFOR16", "FORTE PRIO S.A.", False),
        ("PFOR16", "PRIO S.A.", False),
        ("PFOR16", "ENERGISA S.A.", False),
        ("PFOR16", None, False),
    ],
)
def test_the_letters_of_the_code_must_appear_in_order_in_the_name(
    code: str, company: str | None, expected: bool
) -> None:
    issuers = match_terms(
        [(1, company, ISSUE_DATE, MATURITY_DATE, int(code[-1]))], HeldDebenture(code, ISSUE_DATE, MATURITY_DATE)
    )

    assert codes_of(issuers) == ([code[:4]] if expected else [])


def test_issue_date_maturity_and_number_must_all_agree() -> None:
    debenture = HeldDebenture("PFOR16", ISSUE_DATE, MATURITY_DATE)
    next_day = timedelta(days=1)

    assert match_terms([(1, "PRIO FORTE", ISSUE_DATE, MATURITY_DATE, 6)], debenture)
    assert not match_terms([(1, "PRIO FORTE", ISSUE_DATE, MATURITY_DATE, 5)], debenture)
    assert not match_terms([(1, "PRIO FORTE", ISSUE_DATE, MATURITY_DATE + next_day, 6)], debenture)
    assert not match_terms([(1, "PRIO FORTE", ISSUE_DATE + next_day, MATURITY_DATE, 6)], debenture)
    assert not match_terms([(1, "PRIO FORTE", ISSUE_DATE, MATURITY_DATE, 6)], debenture._replace(maturity_date=None))


def test_two_companies_that_fit_equally_well_give_no_name() -> None:
    terms: list[Terms] = [
        (1, "ENERGISA PARAIBA", ISSUE_DATE, MATURITY_DATE, 1),
        (2, "ENERGISA PARANA", ISSUE_DATE, MATURITY_DATE, 1),
    ]
    debenture = HeldDebenture("ENPA11", ISSUE_DATE, MATURITY_DATE)

    assert not match_terms(terms, debenture)

    # A second debenture that only one of them issued decides.
    second = date(2024, 7, 15)
    issuers = match_terms(
        [*terms, (2, "ENERGISA PARANA", second, MATURITY_DATE, 2)],
        debenture,
        HeldDebenture("ENPA12", second, MATURITY_DATE),
    )
    assert [issuer.cnpj for issuer in issuers] == [company_id(2)]


def test_a_company_with_a_code_of_its_own_does_not_get_another() -> None:
    # CERO would come out as Cemig Distribuição, which already has CMGD.
    file = CompanyFile(
        companies=[Company(company_id(1), "CEMIG DISTRIBUIÇÃO ENERGIA RODOVIAS OESTE")],
        codes=[("CMGD", company_id(1))],
        securities=[IssuedSecurity(company_id(1), (), ISSUE_DATE, MATURITY_DATE, (1,))],
    )
    debentures = [HeldDebenture(code, ISSUE_DATE, MATURITY_DATE) for code in ("CERO11", "CMGD11")]

    assert codes_of(match_codes([file], debentures, [])) == ["CMGD"]


def test_two_codes_for_the_same_company_leave_only_the_one_with_more_matches() -> None:
    later = date(2025, 8, 15)
    terms: list[Terms] = [
        (1, "TRAVESSIA SECURITIZADORA", ISSUE_DATE, MATURITY_DATE, 1),
        (1, "TRAVESSIA SECURITIZADORA", later, MATURITY_DATE, 2),
    ]
    tie = [HeldDebenture(code, ISSUE_DATE, MATURITY_DATE) for code in ("TSCR11", "TRSE11")]

    assert not match_terms(terms, *tie)
    assert codes_of(match_terms(terms, *tie, HeldDebenture("TSCR12", later, MATURITY_DATE))) == ["TSCR"]
