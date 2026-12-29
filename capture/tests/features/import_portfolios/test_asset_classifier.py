from datetime import date
from decimal import Decimal
from typing import Any

import pytest

from fund_capture.features.import_portfolios.application import Application, parse_application
from fund_capture.features.import_portfolios.asset_classifier import AssetClassifier
from fund_capture.features.import_portfolios.records import CdaAsset, CdaLine, IdentifiedAsset
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Delivery
from tests.support.cda_lines import line

INDEX_ETF = Cnpj("10406511000161")
FIAGRO = Cnpj("25382606000160")
BTG_PACTUAL = Cnpj("30306294000145")

CLASSIFIER = AssetClassifier(
    {INDEX_ETF: Delivery(INDEX_ETF, "ISHARES IBOVESPA CLASSE DE ÍNDICE", Decimal(1), is_etf=True)}, {FIAGRO}
)


def key_of(declared: CdaLine) -> str:
    return CLASSIFIER.classify(declared).asset.key


def but(declared: CdaLine, **changes: Any) -> CdaLine:
    return declared._replace(asset=declared.asset._replace(**changes))


@pytest.mark.parametrize(
    ("code", "text", "expected"),
    [
        ("PETR4", "PETROBRAS PN", "EQUITY|PETR4"),
        (None, "Ações - WEGE3", "EQUITY|WEGE3"),
        (None, "BPAC11 - BANCO BTG PACTUAL SA - BPAC11", "EQUITY|BPAC11"),
        (None, "SGPS/SGPS3/BRSGPSACNOR4", "EQUITY|SGPS3"),
        ("ALUP11T", None, "EQUITY|ALUP11"),
        (None, "AAAU US EQUITY", "FOREIGN|AAAU"),
        (None, "BTGP BANCO UNIT", "EQUITY|BTGP BANCO UNIT|30306294000145"),
    ],
)
def test_a_share_is_known_by_the_code_wherever_the_manager_wrote_it(
    code: str | None, text: str | None, expected: str
) -> None:
    declared = line(
        Application.SHARE, security_type="Ação ordinária", code=code, description=text, issuer_cnpj=BTG_PACTUAL
    )

    assert key_of(declared) == expected


def test_a_lent_share_is_the_same_asset_and_a_borrowed_one_is_its_short_side() -> None:
    lending = parse_application("Ações e outros TVM cedidos em empréstimo")

    own = CLASSIFIER.classify(line(Application.SHARE, code="PETR3"))
    lent = CLASSIFIER.classify(line(lending, description="PETR3"))
    borrowed = CLASSIFIER.classify(line(Application.BORROWED_SHARE, code="PETR3"))

    assert own.asset.key == lent.asset.key == asset_key.underlying(borrowed.asset.key)
    assert (borrowed.asset.key, borrowed.value) == ("SHORT|EQUITY|PETR3", -1000)


def test_an_etf_bought_as_a_share_is_the_same_asset_as_its_quota() -> None:
    share = CLASSIFIER.classify(
        line(
            Application.SHARE,
            security_type="Certificado de depósito de ações",
            description="BOVA11",
            issuer_cnpj=INDEX_ETF,
        )
    ).asset
    quota = CLASSIFIER.classify(
        line(Application.FUND_QUOTA, security_type="Fundos de Índice", issuer_cnpj=INDEX_ETF, issuer_name="BOVA")
    ).asset

    assert share == IdentifiedAsset(
        asset_key.fund(INDEX_ETF), AssetType.ETF, "BOVA11", "ISHARES IBOVESPA CLASSE DE ÍNDICE"
    )
    assert quota == share._replace(code=None)


@pytest.mark.parametrize("code", ["B3SA3", "AURA33", "PETR4"])
def test_a_share_is_not_a_quota_even_when_a_manager_filed_its_company_as_a_fund(code: str) -> None:
    assert key_of(line(Application.SHARE, code=code, issuer_cnpj=FIAGRO)) == asset_key.equity(code)


def test_a_share_or_quota_without_a_code_is_known_by_what_the_line_says() -> None:
    unknown_type = line(Application.SHARE, security_type="Outros", code="VALE3")
    quota = line(Application.FUND_QUOTA, issuer_name="FUNDO SOLAR", description="COTAS")

    assert key_of(unknown_type) == "EQUITY|VALE3"
    assert key_of(quota) == "FUND|FUNDO SOLAR"


def test_a_fund_does_not_hold_itself_even_when_it_writes_its_own_cnpj_as_the_issuer() -> None:
    asset = CLASSIFIER.classify(
        line(
            Application.SHARE,
            fund=FIAGRO,
            security_type="Ação ordinária",
            description="Ações Rodovias Tietê",
            issuer_cnpj=FIAGRO,
        )
    ).asset

    assert (asset_key.held_fund(asset.key), asset.type) == (None, AssetType.STOCK)


def test_only_cvm_says_what_an_etf_is() -> None:
    asset = CLASSIFIER.classify(
        line(Application.FUND_QUOTA, security_type="Fundos de Índice", issuer_cnpj=FIAGRO, issuer_name="URA FIAGRO")
    ).asset

    assert (asset.type, asset.name) == (AssetType.FUND, "URA FIAGRO")


@pytest.mark.parametrize(
    ("code", "name", "key", "ticker", "expected_name"),
    [
        ("IAU", "9000105", "FOREIGN|IAU", "IAU", "9000105"),
        ("IAU US", "ISHARES GOLD TRUST", "FOREIGN|IAU", "IAU", "ISHARES GOLD TRUST"),
        ("QQQUS", "QQQ US", "FOREIGN|QQQ", "QQQ", None),
        ("9000158", "VT US Equity", "FOREIGN|VT", "VT", None),
        ("BRK/B", "*** A Definir ***", "FOREIGN|BRK/B", "BRK/B", "*** A Definir ***"),
        ("1", "BRK/B US Equity", "FOREIGN|BRK/B", "BRK/B", None),
        ("1", "NVDA US - NVIDIA CORP - 1000", "FOREIGN|NVDA", "NVDA", "NVIDIA CORP"),
        ("1", "BROADCOM INC - 1000", "FOREIGN|1|BROADCOM INC", None, "BROADCOM INC"),
        (
            "82",
            "GALAXY BBG BITC ETF - KYG376981000 - NAV      - 1.000,32",
            "FOREIGN|82|GALAXY BBG BITC ETF - KYG376981000 - NAV",
            None,
            "GALAXY BBG BITC ETF - KYG376981000 - NAV",
        ),
        ("9000032", "ISHARES CORE SP500", "FOREIGN|9000032|ISHARES CORE SP500", None, "ISHARES CORE SP500"),
        ("1", "RUSSELL 2000", "FOREIGN|1|RUSSELL 2000", None, "RUSSELL 2000"),
    ],
)
def test_a_foreign_asset_is_known_by_the_ticker_or_else_by_the_name(
    code: str, name: str, key: str, ticker: str | None, expected_name: str | None
) -> None:
    # The date is made up, and changes from one lot to the next.
    declared = line(
        Application.FOREIGN,
        security_type="Fundos Offshore",
        code=code,
        issuer_name=name,
        maturity_date=date(2049, 12, 31),
    )

    asset = CLASSIFIER.classify(declared).asset

    assert (asset.key, asset.code, asset.name) == (key, ticker, expected_name)
    assert CLASSIFIER.classify(but(declared, maturity_date=date(2050, 1, 1))).asset == asset


@pytest.mark.parametrize(
    ("maturity_date", "expected"),
    [
        (date(2027, 1, 21), "FOREIGN|TREAS|TREASURY BILL|2027-01-21"),
        (date(2027, 3, 18), "FOREIGN|TREAS|TREASURY BILL|2027-03-18"),
    ],
)
def test_two_foreign_bonds_with_the_same_code_differ_by_the_maturity(maturity_date: date, expected: str) -> None:
    declared = line(
        Application.FOREIGN,
        security_type="Bonds e Treasury",
        code="TREAS",
        issuer_name="TREASURY BILL",
        maturity_date=maturity_date,
    )

    assert key_of(declared) == expected


def test_a_government_bond_is_known_by_code_and_maturity_and_a_repo_is_not_a_bond() -> None:
    bond = line(Application.GOVERNMENT_BOND, code="210100", maturity_date=date(2028, 9, 1))

    assert key_of(bond) == "BOND|210100|2028-09-01"
    assert key_of(but(bond, application=Application.REPO)) == "REPO"


def test_a_debenture_is_known_by_the_code_or_else_by_issuer_and_terms() -> None:
    debenture = line(Application.DEBENTURE, security_type="Debênture simples")

    assert key_of(but(debenture, code="RENTA5", description="DEB")) == "DEBENTURE|RENTA5"
    assert key_of(but(debenture, description="DEBENTURE AEGPB5")) == "DEBENTURE|AEGPB5"
    assert (
        key_of(
            but(
                debenture,
                description="CETIP - DEBENTURE",
                issuer_cnpj=Cnpj("12321274000161"),
                maturity_date=date(2031, 6, 10),
            )
        )
        == "DEBENTURE|DEBENTURE SIMPLES|CETIP - DEBENTURE|12321274000161|2031-06-10"
    )


def test_two_deposits_in_the_same_bank_differ_by_maturity_and_rate() -> None:
    deposit = line(
        Application.DEPOSIT,
        security_type="CDB/ RDB",
        issuer_cnpj=BTG_PACTUAL,
        maturity_date=date(2027, 11, 11),
        index_code="DI1",
        index_percentage=Decimal(100),
        spread=Decimal("0.49"),
    )

    assert key_of(deposit) == "DEPOSIT|CDB/ RDB|30306294000145|2027-11-11|DI1|100|0.49"
    assert key_of(but(deposit, spread=Decimal("0.5"))) != key_of(deposit)
    assert key_of(but(deposit, maturity_date=date(2027, 11, 12))) != key_of(deposit)


@pytest.mark.parametrize(
    ("application", "expected"),
    [
        (Application.BOUGHT_OPTION, "OPTION|B3SAL16|2026-12-18"),
        (Application.WRITTEN_OPTION, "SHORT|OPTION|B3SAL16|2026-12-18"),
        (Application.BOUGHT_FUTURE, "FUTURE|B3SAL16|2026-12-18"),
        (Application.SOLD_FUTURE, "SHORT|FUTURE|B3SAL16|2026-12-18"),
        (Application.FORWARD, "FORWARD|B3SAL16|2026-12-18"),
        (Application.FORWARD_OBLIGATION, "FORWARD_OBLIGATION|B3SAL16|2026-12-18"),
    ],
)
def test_the_two_sides_of_a_derivative_are_different_assets(application: Application, expected: str) -> None:
    assert key_of(line(application, code="B3SAL16", maturity_date=date(2026, 12, 18))) == expected


@pytest.mark.parametrize(
    ("asset", "expected"),
    [
        (
            CdaAsset(Application.BOUGHT_FUTURE, code="DI1FUTF28", maturity_date=date(2028, 1, 3)),
            "FUTURE|DI1F28",
        ),
        (CdaAsset(Application.BOUGHT_FUTURE, description="DI FUTURO BMF - 03/01/2028"), "FUTURE|DI1F28"),
        (
            CdaAsset(Application.BOUGHT_OPTION, code="ABEVE154", maturity_date=date(2026, 5, 15)),
            "OPTION|ABEVE154|2026-05-15",
        ),
        (CdaAsset(Application.BOUGHT_OPTION, description="ABEVE154 - 15/05/2026"), "OPTION|ABEVE154|2026-05-15"),
    ],
)
def test_the_same_contract_has_one_key_whatever_the_manager_writes(asset: CdaAsset, expected: str) -> None:
    assert key_of(line(asset.application)._replace(asset=asset)) == expected


def test_without_a_code_the_type_tells_the_call_from_the_put_of_the_same_company() -> None:
    call = line(Application.BOUGHT_OPTION, security_type="Opção de compra", description="COSAN S.A.1")

    assert key_of(call) == "OPTION|OPCAO DE COMPRA|COSAN S.A.1"
    assert key_of(but(call, security_type="Opção de venda")) == "OPTION|OPCAO DE VENDA|COSAN S.A.1"
    assert key_of(but(call, application=Application.WRITTEN_OPTION)) == "SHORT|OPTION|OPCAO DE COMPRA|COSAN S.A.1"


@pytest.mark.parametrize(
    ("application", "expected"),
    [
        (Application.SHARE, 1000),
        (Application.GOVERNMENT_BOND, 1000),
        (Application.REPO, None),
        (Application.CASH, None),
        (Application.SWAP_PAYABLE, None),
    ],
)
def test_cash_and_repos_have_no_quantity(application: Application, expected: int | None) -> None:
    assert CLASSIFIER.classify(line(application, code="210100")).quantity == expected
