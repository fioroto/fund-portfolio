"""The three kinds of files that CVM publishes about public companies. Each one tells a part."""

import re
from collections.abc import Iterator, Sequence
from dataclasses import dataclass
from datetime import date
from pathlib import Path
from typing import NamedTuple

from fund_capture.shared.cnpj import Cnpj, parse_cnpj
from fund_capture.shared.cvm_files import CvmCsv, CvmZip, clean, open_zip

ISSUER_CODE_LENGTH = 4
_HOLDING_PREFIX = "EMP. ADM. PART. - "

#: The sectors that the form writes in one way for holdings and in another for the other companies.
_SECTORS_OF_HOLDINGS = {
    "CONST. CIVIL, MAT. CONST. E DECORAÇÃO": "Construção Civil, Mat. Constr. e Decoração",
    "MÁQS., EQUIP., VEÍC. E PEÇAS": "Máquinas, Equipamentos, Veículos e Peças",
}

#: RENT3, or only RENT.
_SHARE_CODE = re.compile(r"(?<![A-Z0-9])(?P<issuer>[A-Z][A-Z0-9]{3})(?:[0-9]{1,2})?(?![A-Z0-9])")

#: RENTA5, PFOR16.
_DEBENTURE_CODE = re.compile(r"(?<![A-Z0-9])[A-Z][A-Z0-9]{3}[A-Z0-9][0-9](?![A-Z0-9])")

#: "6ª (SEXTA) EMISSÃO", "6A. EMISSAO", "06 EMISSÃO".
_ISSUE_NUMBER = re.compile(r"(?P<number>[0-9]{1,2})\s*[ªº°A.]*\s*(?:\([^)]*\)\s*)?EMISS")


class Company(NamedTuple):
    """A company that is or was registered at CVM."""

    cnpj: Cnpj
    legal_name: str | None = None
    trade_name: str | None = None
    sector: str | None = None

    def update(self, newer: "Company") -> "Company":
        """The same company with what a newer file says about it."""
        return Company(
            self.cnpj,
            newer.legal_name or self.legal_name,
            newer.trade_name or self.trade_name,
            newer.sector or self.sector,
        )


class IssuedSecurity(NamedTuple):
    """A debenture or other security that a company describes in its reference form."""

    cnpj: Cnpj

    #: Every text of the description that looks like the code of a debenture.
    codes: tuple[str, ...]
    issue_date: date | None
    maturity_date: date | None

    #: Last digit of the number of the issue, which is also the last digit of the code: RENTA5 is of the 5th, 15th or
    #: 25th issue. Empty when the security is not a debenture.
    issue_digits: tuple[int, ...]


@dataclass(frozen=True, slots=True)
class CompanyFile:
    """What one file says about public companies."""

    companies: Sequence[Company] = ()

    #: The first four letters of the codes that each company declares as its own.
    codes: Sequence[tuple[str, Cnpj]] = ()
    securities: Sequence[IssuedSecurity] = ()


def read_register(path: Path) -> CompanyFile:
    """The register of companies (``cad_cia_aberta.csv``): names."""
    companies: dict[Cnpj, Company] = {}
    with path.open("rb") as content:
        csv = CvmCsv(content, path.name)
        cnpj_column = csv.column("CNPJ_CIA")
        legal_name_column = csv.column("DENOM_SOCIAL")
        trade_name_column = csv.column("DENOM_COMERC")
        status_column = csv.column("SIT")
        for row in csv.rows():
            cnpj = parse_cnpj(row[cnpj_column])

            # A company that registered again has a line for each time. The active one is the one that counts.
            if cnpj and (cnpj not in companies or clean(row[status_column]) == "ATIVO"):
                legal_name, trade_name = clean(row[legal_name_column]), clean(row[trade_name_column])
                companies[cnpj] = Company(cnpj, legal_name or None, trade_name or None)
    return CompanyFile(companies=list(companies.values()))


def read_registration_forms(path: Path) -> CompanyFile:
    """The registration forms of a year (``fca_cia_aberta_2026.zip``): sector and codes of the shares."""
    with open_zip(path) as files:
        return CompanyFile(companies=list(_read_companies(files)), codes=list(_read_codes(files)))


def read_reference_forms(path: Path) -> CompanyFile:
    """The reference forms of a year (``fre_cia_aberta_2026.zip``): debentures of each company."""
    with open_zip(path) as files:
        return CompanyFile(securities=list(_read_securities(files)))


def _read_companies(files: CvmZip) -> Iterator[Company]:
    csv = files.open_csv("fca_cia_aberta_geral")
    cnpj_column = csv.column("CNPJ_Companhia")
    legal_name_column = csv.column("Nome_Empresarial")
    sector_column = csv.column("Setor_Atividade")
    for row in csv.rows():
        if cnpj := parse_cnpj(row[cnpj_column]):
            yield Company(cnpj, clean(row[legal_name_column]) or None, sector=_read_sector(clean(row[sector_column])))


def _read_sector(text: str) -> str | None:
    """The holding of a bank is in the same sector as the bank."""
    if not text.upper().startswith(_HOLDING_PREFIX):
        return text or None
    sector = text[len(_HOLDING_PREFIX) :]
    return _SECTORS_OF_HOLDINGS.get(sector.upper(), sector)


def _read_codes(files: CvmZip) -> Iterator[tuple[str, Cnpj]]:
    csv = files.open_csv("fca_cia_aberta_valor_mobiliario")
    cnpj_column = csv.column("CNPJ_Companhia")
    code_column = csv.column("Codigo_Negociacao")
    for row in csv.rows():
        if cnpj := parse_cnpj(row[cnpj_column]):
            text = row[code_column].upper()
            yield from ((match["issuer"], cnpj) for match in _SHARE_CODE.finditer(text))
            yield from ((code[:ISSUER_CODE_LENGTH], cnpj) for code in _DEBENTURE_CODE.findall(text))


def _read_securities(files: CvmZip) -> Iterator[IssuedSecurity]:
    csv = files.open_csv("fre_cia_aberta_outro_valor_mobiliario")
    cnpj_column = csv.column("CNPJ_Companhia")
    type_column = csv.column("Valor_Mobiliario")
    identification_column = csv.column("Identificacao_Valor_Mobiliario")
    issue_date_column = csv.column("Data_Emissao")
    maturity_date_column = csv.column("Data_Vencimento")
    for row in csv.rows():
        cnpj = parse_cnpj(row[cnpj_column])
        if cnpj is None:
            continue

        # Most companies write the code in one of the free texts, never in the same one.
        texts = [clean(text).upper() for text in row]
        codes = dict.fromkeys(code for text in texts for code in _DEBENTURE_CODE.findall(text))
        yield IssuedSecurity(
            cnpj,
            tuple(codes),
            csv.date(row, issue_date_column),
            csv.date(row, maturity_date_column),
            _find_issue_digits(texts[identification_column], texts) if "DEB" in texts[type_column] else (),
        )


def _find_issue_digits(identification: str, texts: Sequence[str]) -> tuple[int, ...]:
    """The last digit of "15ª Emissão" is 5.

    When the name of the security does not say it, the first mention in the other texts does.
    """
    matches = list(_ISSUE_NUMBER.finditer(identification)) or list(filter(None, map(_ISSUE_NUMBER.search, texts)))[:1]
    return tuple(dict.fromkeys(int(match["number"]) % 10 for match in matches))
