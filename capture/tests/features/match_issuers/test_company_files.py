import io
import re
import zipfile
from collections.abc import Callable
from datetime import date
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
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.cvm_files import InvalidFileError
from tests.support import company_excerpt

ITAUSA = Cnpj("61532644000115")
RAIA_DROGASIL = Cnpj("61585865000151")
VALE = Cnpj("33592510000154")
PRIO_FORTE = Cnpj("08926302000105")

Reader = Callable[[Path], CompanyFile]
Read = Callable[[Reader, bytes], CompanyFile]


@pytest.fixture
def read(tmp_path: Path) -> Read:
    def read(reader: Reader, content: bytes) -> CompanyFile:
        path = tmp_path / "file"
        path.write_bytes(content)
        return reader(path)

    return read


def reference_forms(security_type: str, identification: str, other_text: str) -> bytes:
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, "w") as archive:
        text = (
            "CNPJ_Companhia;Valor_Mobiliario;Identificacao_Valor_Mobiliario;Data_Emissao;Data_Vencimento;"
            "Outras_Caracteristicas_Relevantes\r\n"
            f"16.670.085/0001-55;{security_type};{identification};2023-08-11;2033-08-11;{other_text}\r\n"
        )
        archive.writestr("fre_cia_aberta_outro_valor_mobiliario_2026.csv", text.encode("latin-1"))
    return stream.getvalue()


def securities_of(file: CompanyFile, cnpj: Cnpj) -> list[IssuedSecurity]:
    return [security for security in file.securities if security.cnpj == cnpj]


def test_reads_the_names_of_the_register(read: Read) -> None:
    companies = read(read_register, company_excerpt.register()).companies

    assert Company(RAIA_DROGASIL, "RAIA DROGASIL S.A.", "DROGASIL SA") in companies


@pytest.mark.parametrize(
    ("first_status", "second_status", "expected"),
    [("ATIVO", "CANCELADA", "FIRST"), ("CANCELADA", "ATIVO", "SECOND"), ("CANCELADA", "CANCELADA", "FIRST")],
)
def test_the_active_registration_wins(read: Read, first_status: str, second_status: str, expected: str) -> None:
    content = (
        "CNPJ_CIA;DENOM_SOCIAL;DENOM_COMERC;SIT\r\n"
        f"08.926.302/0001-05;FIRST;;{first_status}\r\n"
        f"08.926.302/0001-05;SECOND;;{second_status}\r\n"
    )

    companies = read(read_register, content.encode("latin-1")).companies

    assert [company.legal_name for company in companies] == [expected]


def test_reads_the_codes_of_the_shares(read: Read) -> None:
    codes = read(read_registration_forms, company_excerpt.registration_forms()).codes

    assert ("ITSA", ITAUSA) in codes
    assert not any(code.isdigit() for code, _ in codes)


# CVM writes "Emp. Adm. Part. - Máqs., Equip., Veíc. e Peças" for WEG and the full name for Embraer.
@pytest.mark.parametrize(
    ("legal_name", "sector"),
    [
        ("ITAÚSA S.A.", "Intermediação Financeira"),
        ("EMBRAER S.A.", "Máquinas, Equipamentos, Veículos e Peças"),
        ("WEG S.A.", "Máquinas, Equipamentos, Veículos e Peças"),
        ("CONSTRUTORA TENDA S.A.", "Construção Civil, Mat. Constr. e Decoração"),
        ("MULTIPLAN - EMPREEND IMOBILIARIOS S.A.", "Construção Civil, Mat. Constr. e Decoração"),
    ],
)
def test_a_holding_is_in_the_sector_of_the_companies_that_it_holds(read: Read, legal_name: str, sector: str) -> None:
    companies = read(read_registration_forms, company_excerpt.registration_forms()).companies

    assert [company.sector for company in companies if company.legal_name == legal_name] == [sector]


def test_finds_the_code_of_a_debenture_in_the_free_texts(read: Read) -> None:
    (security,) = securities_of(read(read_reference_forms, company_excerpt.reference_forms()), VALE)

    assert security.codes == ("CVRDA6",)
    assert (security.issue_date, security.issue_digits) == (date(1997, 7, 8), (6,))


def test_reads_the_terms_of_a_debenture_without_a_code(read: Read) -> None:
    securities = securities_of(read(read_reference_forms, company_excerpt.reference_forms()), PRIO_FORTE)

    assert [(security.issue_date, security.maturity_date, security.issue_digits) for security in securities] == [
        (date(2025, 7, 15), date(2030, 7, 15), (6,)),
        (date(2025, 7, 15), date(2032, 7, 15), (6,)),
    ]


@pytest.mark.parametrize(
    ("identification", "other_text", "expected"),
    [
        ("25ª emissão da Localiza Rent a Car S.A.", "", (5,)),
        ("6A. (SEXTA) EMISSÃO", "", (6,)),
        ("11 EMISSAO", "", (1,)),
        ("1ª e 2ª séries", "10ª Emissão, depois da 9ª Emissão", (0,)),
        ("RENTA5", "", ()),
    ],
)
def test_finds_the_number_of_the_issue(
    read: Read, identification: str, other_text: str, expected: tuple[int, ...]
) -> None:
    (security,) = read(read_reference_forms, reference_forms("Debêntures", identification, other_text)).securities

    assert security.issue_digits == expected


def test_only_debentures_have_the_number_of_the_issue(read: Read) -> None:
    (security,) = read(read_reference_forms, reference_forms("Notas Comerciais", "1ª emissão", "")).securities

    assert security.issue_digits == ()


@pytest.mark.parametrize(
    ("reader", "content", "problem"),
    [
        (read_register, company_excerpt.registration_forms(), "column CNPJ_CIA"),
        (read_registration_forms, company_excerpt.reference_forms(), "does not have fca_cia_aberta_geral"),
        (read_reference_forms, company_excerpt.reference_forms("Data_Emissao", "Emissao"), "column Data_Emissao"),
    ],
    ids=["register", "registration forms", "reference forms"],
)
def test_refuses_a_file_in_another_format(read: Read, reader: Reader, content: bytes, problem: str) -> None:
    with pytest.raises(InvalidFileError, match=re.escape(problem)):
        read(reader, content)
