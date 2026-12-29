"""Finds the company behind the first four letters of a code.

Most codes are declared by the company itself. For the other debentures, looks for the only company with an issue on
the same dates.
"""

from collections import Counter, defaultdict
from collections.abc import Callable, Hashable, Iterable, Mapping, Sequence
from datetime import date
from typing import NamedTuple, TypeVar

from fund_capture.features.match_issuers.company_files import ISSUER_CODE_LENGTH, Company, CompanyFile
from fund_capture.features.match_issuers.held_securities import HeldDebenture, HeldShare
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Issuer
from fund_capture.shared.plain_text import without_accents

_Key = TypeVar("_Key", bound=Hashable)

#: Words that say what a company is, and are not part of the abbreviation in its code.
_GENERIC_WORDS = frozenset(
    "CIA COMPANHIA CONC CONCESSIONARIA RODOVIAS RODOVIA SIST SISTEMA BANCO BCO EMPRESA GRUPO "
    "CENTRAIS USINA USINAS CENTRO SOCIEDADE DAS DOS DE DO DA E AUTOPISTA".split()
)


class _Candidate(NamedTuple):
    issuer_code: str
    cnpj: Cnpj

    #: How many debentures of the code agree with an issue of the company.
    debentures: int


def match_codes(
    files: Sequence[CompanyFile], debentures: Sequence[HeldDebenture], shares: Sequence[HeldShare]
) -> list[Issuer]:
    """``files`` go from the oldest to the newest, and the newest wins. ``shares`` start with the most common."""
    companies = _merge_companies(files)
    declared = _find_declared_codes(files, debentures, shares, companies)
    matched = _match_by_terms(files, debentures, companies, declared)

    def describe(issuer_code: str, cnpj: Cnpj, is_declared: bool) -> Issuer:
        company = companies.get(cnpj) or Company(cnpj)
        return Issuer(issuer_code, cnpj, company.trade_name, company.legal_name, company.sector, is_declared)

    return [
        *(describe(issuer_code, cnpj, True) for issuer_code, cnpj in declared.items()),
        *(describe(issuer_code, cnpj, False) for issuer_code, cnpj in matched.items()),
    ]


def _merge_companies(files: Sequence[CompanyFile]) -> dict[Cnpj, Company]:
    companies: dict[Cnpj, Company] = {}
    for file in files:
        for company in file.companies:
            older = companies.get(company.cnpj)
            companies[company.cnpj] = older.update(company) if older else company
    return companies


def _find_declared_codes(
    files: Sequence[CompanyFile],
    debentures: Sequence[HeldDebenture],
    shares: Sequence[HeldShare],
    companies: Mapping[Cnpj, Company],
) -> dict[str, Cnpj]:
    declared = {issuer_code: cnpj for file in files for issuer_code, cnpj in file.codes}

    # In a free text, only what is known to be the code of a debenture counts as one.
    debenture_codes = {debenture.code for debenture in debentures}
    for file in files:
        for security in file.securities:
            for code in debenture_codes.intersection(security.codes):
                declared[code[:ISSUER_CODE_LENGTH]] = security.cnpj

    # Some companies declare a wrong code. For them, what the funds write next to the share decides.
    for share in shares:
        if share.issuer_cnpj in companies:
            declared.setdefault(share.issuer_code, share.issuer_cnpj)
    return declared


def _match_by_terms(
    files: Sequence[CompanyFile],
    debentures: Sequence[HeldDebenture],
    companies: Mapping[Cnpj, Company],
    declared: Mapping[str, Cnpj],
) -> dict[str, Cnpj]:
    """The only step that deduces.

    It demands the same issue date, maturity date and number of the issue, the four letters in the name of the company,
    a single candidate, and a company without another code.
    """
    issuer_codes = {debenture.code[:ISSUER_CODE_LENGTH] for debenture in debentures}
    companies_with_code = {declared[issuer_code] for issuer_code in issuer_codes if issuer_code in declared}
    companies_by_terms: defaultdict[tuple[date, date, int], set[Cnpj]] = defaultdict(set)
    for file in files:
        for security in file.securities:
            if security.issue_date and security.maturity_date:
                for digit in security.issue_digits:
                    companies_by_terms[security.issue_date, security.maturity_date, digit].add(security.cnpj)

    counts: Counter[tuple[str, Cnpj]] = Counter()
    for code, issue_date, maturity_date in debentures:
        issuer_code, last = code[:ISSUER_CODE_LENGTH], code[-1]
        if issuer_code in declared or issue_date is None or maturity_date is None or last not in "0123456789":
            continue
        for cnpj in companies_by_terms.get((issue_date, maturity_date, int(last)), ()):
            company = companies.get(cnpj)
            legal_name = company.legal_name if company else None
            if cnpj not in companies_with_code and _is_abbreviation(issuer_code, legal_name):
                counts[issuer_code, cnpj] += 1

    # One company for each code, and then one code for each company. A tie means that nobody knows.
    candidates = [_Candidate(issuer_code, cnpj, count) for (issuer_code, cnpj), count in counts.items()]
    best = _single_best(_single_best(candidates, lambda item: item.issuer_code), lambda item: item.cnpj)
    return {candidate.issuer_code: candidate.cnpj for candidate in best}


def _single_best(candidates: Iterable[_Candidate], key: Callable[[_Candidate], _Key]) -> list[_Candidate]:
    groups: defaultdict[_Key, list[_Candidate]] = defaultdict(list)
    for candidate in candidates:
        groups[key(candidate)].append(candidate)
    best = []
    for group in groups.values():
        first, *others = sorted(group, key=lambda candidate: -candidate.debentures)
        if not others or first.debentures > others[0].debentures:
            best.append(first)
    return best


def _is_abbreviation(issuer_code: str, company_name: str | None) -> bool:
    """Whether the letters of the code appear in the name of the company, in order and from the first one.

    PFOR is Prio Forte. An A at the end may stand for "S.A.", as in TSSA.
    """
    words = _words(company_name or "")
    return _has_letters(issuer_code, words) or _has_letters(
        issuer_code, [word for word in words if word not in _GENERIC_WORDS]
    )


def _has_letters(issuer_code: str, words: Sequence[str]) -> bool:
    if not words or words[0][0] != issuer_code[0]:
        return False
    found = 0
    for letter in "".join(words):
        if found < ISSUER_CODE_LENGTH and letter == issuer_code[found]:
            found += 1
    return found == ISSUER_CODE_LENGTH or (found == ISSUER_CODE_LENGTH - 1 and issuer_code[-1] == "A")


def _words(name: str) -> list[str]:
    """The words in capital letters, without accents and without "S.A."."""
    plain = without_accents(name.upper())
    letters = "".join(letter if letter.isascii() and letter.isalnum() else " " for letter in plain)
    return f" {letters} ".replace(" S A ", " ").replace(" SA ", " ").split()
