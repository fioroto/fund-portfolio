from collections.abc import Mapping
from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.name_assets.asset_name_builder import AssetNameBuilder
from fund_capture.features.name_assets.declarations import Statement
from fund_capture.features.name_assets.fund_directory import KnownFund
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, Issuer, NamedAsset

NOVEMBER = date(2026, 11, 30)
PETROBRAS = Cnpj("33000167000101")
LOCALIZA = Cnpj("16670085000155")
BTG_PACTUAL = Cnpj("30306294000145")
EXCHANGE = Cnpj("09346601000125")
IBOVESPA_ETF = Cnpj("10406511000161")
MASTER_FUND = Cnpj("20485420000112")
RECEIVABLES_FUND = Cnpj("25382606000160")

ISSUERS = [
    Issuer("PETR", PETROBRAS, "PETROBRAS", "PETROLEO BRASILEIRO S.A. PETROBRAS", "Petróleo e Gás", is_declared=True),
    Issuer("RENT", LOCALIZA, "LOCALIZA", "LOCALIZA RENT A CAR S.A.", "Serviços Transporte e Logística", True),
    Issuer("BPAC", BTG_PACTUAL, "BANCO BTG PACTUAL S.A.", "BANCO BTG PACTUAL S.A.", "Bancos", is_declared=False),
    Issuer("B3SA", EXCHANGE, "B3", "B3 S.A. - BRASIL, BOLSA, BALCÃO", "Bolsas de Valores", is_declared=True),
]
FUNDS = [
    KnownFund(IBOVESPA_ETF, cvm_name="ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA", is_etf=True),
    KnownFund(MASTER_FUND, listed_name="Nome da Lista", cvm_name="FUNDO MASTER DE INVESTIMENTO EM AÇÕES"),
    KnownFund(RECEIVABLES_FUND, ticker="SOLR11", cvm_name="SOLAR FUNDO DE INVESTIMENTO EM DIREITOS CREDITÓRIOS"),
]


def say(key: AssetKey, asset_type: AssetType, code: str | None = None, name: str | None = None) -> Declaration:
    return Declaration(key, asset_type, asset_code=code, declared_name=name)


#: The exchange calls the company by its trade name, which CVM has too.
PETROBRAS_SHARE = say(asset_key.equity("PETR4"), AssetType.STOCK, "PETR4", "PETROBRAS PN EDJ N2")._replace(
    isin="BRPETRACNPR6"
)


def build(
    key: AssetKey, *said: Declaration | tuple[Declaration, int], tickers: Mapping[AssetKey, AssetKey] | None = None
) -> NamedAsset:
    """Each declaration is of one fund, or comes with the number of funds."""
    counted = [(PETROBRAS_SHARE, 100), *(item if isinstance(item[1], int) else (item, 1) for item in said)]
    statements = [Statement(declared, NOVEMBER, funds) for declared, funds in counted]
    return AssetNameBuilder(statements, ISSUERS, FUNDS, tickers or {}).name(key)


def name(declared: Declaration) -> NamedAsset:
    return build(declared.asset_key, declared)


def text(asset: NamedAsset) -> str:
    return f"{asset.asset_name} / {asset.asset_description or ''} / {asset.issuer or ''}"


@pytest.mark.parametrize(
    ("code", "share_name", "expected", "description", "sector"),
    [
        ("PETR4", "PETROBRAS PN EDJ N2", "Petrobras", "PETR4, ação preferencial", "Petróleo e Gás"),
        ("PETR3", None, "Petrobras", "PETR3, ação ordinária", "Petróleo e Gás"),
        ("BPAC11", "BTGP BANCO UNT N2", "Banco BTG Pactual", "BPAC11, unit", "Bancos"),
        ("PETR12", None, "Petrobras", "PETR12, direito de subscrição", None),
        ("PETR9", None, "Petrobras", "PETR9, recibo de subscrição", None),
        ("SOLR12", None, "Solar", "SOLR12, direito de subscrição", None),
        ("HERT3", "HERTZ ON NM", "Hertz", "HERT3, ação ordinária", None),
        ("HERT3", None, "HERT3", "HERT3, ação ordinária", None),
    ],
)
def test_a_share_has_the_name_of_its_company_and_the_code_says_the_class(
    code: str, share_name: str | None, expected: str, description: str, sector: str | None
) -> None:
    # Every one of them is filed as a common share.
    asset = name(say(asset_key.equity(code), AssetType.STOCK, code, share_name)._replace(isin="BRXXXXACNOR0"))

    assert (asset.asset_name, asset.asset_description, asset.sector) == (expected, description, sector)
    assert asset.asset_code == code


@pytest.mark.parametrize(
    ("code", "share_name", "expected", "description"),
    [
        ("LILY34", "LILLY DRN", "Lilly", "LILY34, BDR"),
        ("BIVB39", "CORE SP 500 DRN", "Core SP 500", "BIVB39, BDR de ETF"),
    ],
)
def test_a_bdr_has_the_short_name_of_the_exchange(code: str, share_name: str, expected: str, description: str) -> None:
    asset = name(say(asset_key.equity(code), AssetType.BDR, code, share_name)._replace(isin="BRXXXXBDR001"))

    assert (asset.asset_name, asset.asset_description) == (expected, description)
    assert (asset.issuer, asset.sector) == (expected, None)


def test_a_share_without_code_still_finds_its_company() -> None:
    by_cnpj = say(asset_key.create("EQUITY", "PETR DIR ORD"), AssetType.SUBSCRIPTION_RIGHT, name="PETR DIR ORD")
    by_name = say(asset_key.create("EQUITY", "LOCALIZA RENT A CAR"), AssetType.STOCK, name="LOCALIZA RENT A CAR")
    unlisted = say(asset_key.create("EQUITY", "9CENTRA"), AssetType.STOCK, name="9CENTRA - CENTRA MOVEIS S/A - 9CENTRA")

    assert (
        text(name(by_cnpj._replace(issuer_cnpj=PETROBRAS)))
        == "Petrobras / PETR DIR ORD, direito ou recibo de subscrição / Petrobras"
    )
    assert text(name(by_name)) == "Localiza / LOCALIZA RENT A CAR, ação sem código / Localiza"
    assert text(name(unlisted)) == "Centra Moveis / Ação sem código / "


def test_a_short_position_has_the_name_of_the_asset_and_says_that_it_is_short() -> None:
    asset = build(asset_key.to_short(asset_key.equity("PETR4")))

    assert text(asset) == "Petrobras / PETR4, ação preferencial, posição vendida / Petrobras"
    assert asset.asset_key == "SHORT|EQUITY|PETR4"


def test_a_quota_has_the_name_of_the_fund_without_the_legal_part() -> None:
    etf = name(say(asset_key.fund(IBOVESPA_ETF), AssetType.ETF, "BOVA11", "BOVA"))
    receivables = name(
        say(
            asset_key.fund(RECEIVABLES_FUND),
            AssetType.FUND,
            name="SOLAR FUNDO DE INVESTIMENTO EM DIREITOS CREDITÓRIOS",
        )
    )

    assert text(etf) == "iShares Ibovespa / BOVA11, ETF / "
    assert (etf.asset_type, etf.held_fund_cnpj) == (AssetType.ETF, IBOVESPA_ETF)
    assert text(receivables) == "Solar / SOLR11, FIDC / "
    assert (receivables.asset_type, receivables.held_fund_cnpj) == (AssetType.FUND, RECEIVABLES_FUND)


def test_the_name_in_the_list_wins_over_the_one_at_cvm() -> None:
    assert name(say(asset_key.fund(MASTER_FUND), AssetType.FUND, name="OUTRO NOME")).asset_name == "Nome da Lista"


def test_a_quota_without_cnpj_has_the_name_in_the_line() -> None:
    named = name(say(asset_key.create("FUND", "FUNDO SOLAR"), AssetType.FUND, name="FUNDO SOLAR FIDC"))
    nameless = name(say(asset_key.create("FUND"), AssetType.FUND))
    share = name(say(asset_key.create("FUND", "PETR4"), AssetType.FUND, "PETR4"))

    assert (text(named), named.is_identified) == ("Solar / Cota de fundo / ", True)
    assert (text(nameless), nameless.is_identified) == ("Fundo não identificado / Cota de fundo / ", False)
    assert share.asset_name == "Petrobras"


def test_an_etf_filed_without_cnpj_is_found_by_the_ticker() -> None:
    key = asset_key.equity("BOVA11")

    asset = build(key, say(asset_key.fund(IBOVESPA_ETF), AssetType.ETF, "BOVA11"), say(key, AssetType.ETF, "BOVA11"))

    assert (asset.asset_name, asset.held_fund_cnpj) == ("iShares Ibovespa", IBOVESPA_ETF)


def test_a_foreign_ticker_takes_the_name_that_the_other_funds_give_to_it() -> None:
    key = asset_key.foreign("MCHI")

    asset = build(
        key,
        (say(key, AssetType.FOREIGN, "MCHI", "9000105"), 50),
        (say(key, AssetType.FOREIGN, "MCHI", "ISHARES MSCI AC FE EX-JAPAN"), 20),
        (say(key, AssetType.FOREIGN, "MCHI", "ISHARES MSCI CHINA ETF"), 5),
    )

    assert text(asset) == "iShares MSCI China ETF / MCHI, ETF no exterior / "


def test_a_foreign_future_has_the_code_and_the_maturity() -> None:
    key = asset_key.create("FOREIGN", "TY/Z6", None, "2026-12-21")

    asset = name(say(key, AssetType.FOREIGN)._replace(security_type="Contrato Futuro"))

    assert text(asset) == "TY/Z6 / Futuro no exterior, vence em 21/12/2026 / "


def test_a_number_that_was_beside_a_ticker_is_the_asset_of_the_ticker() -> None:
    numbered = asset_key.create("FOREIGN", "9000170", "SPDR SP BIOTECH ETF")
    ticker = asset_key.foreign("NLR")

    asset = build(
        numbered,
        (say(numbered, AssetType.FOREIGN, name="SPDR SP BIOTECH ETF"), 2),
        (say(ticker, AssetType.FOREIGN, "NLR", "9000170"), 10),
        say(ticker, AssetType.FOREIGN, "NLR", "VANECK URANIUM NUCLEAR ETF"),
        tickers={numbered: ticker},
    )

    assert text(asset) == "VanEck Uranium Nuclear ETF / NLR, ETF no exterior / "
    assert (asset.asset_key, asset.asset_code) == (numbered, "NLR")


@pytest.mark.parametrize(
    ("security_type", "code", "line", "expected", "description"),
    [
        ("Ação ordinária", "82", "3VINHIGH - VINLAND MACRO HIGH - 3VINHIGH", "Vinland Macro High", "Ação no exterior"),
        ("Fundos Offshore", None, "*** A Definir ***", "Fundo no exterior", "Nome não informado"),
        ("Fundos Offshore", "HOTEL LISBOA", "*** A Definir ***", "Hotel Lisboa", "Fundo no exterior"),
        ("Outros", "HYPE USD DFI", "*** A Definir ***", "Hype USD", "Ativo no exterior"),
        ("Outros", "ONDO USD C20", "CRIPTO", "Ondo USD", "Ativo no exterior"),
        ("Outros", "BTC USD C20", "BTC USD C20", "BTC USD", "Ativo no exterior"),
        ("Outros", "METRIX USD 2", "*** A Definir ***", "Metrix USD 2", "Ativo no exterior"),
        ("Outros", "OUTROS_124", None, "Ativo no exterior", "Nome não informado"),
        ("Outros", "82", "BROKERNAMECU", "Ativo no exterior", "Nome não informado"),
        (None, None, "GLOBAL OPPORTUNITIES", "Global Opportunities", "Ativo no exterior"),
        ("Opção de compra", None, "APPLE INC", "Apple Inc", "Opção no exterior"),
        ("Ação ordinária", "1", "WALT DISNEY CO/THE", "Walt Disney Co", "Ação no exterior"),
        ("Título da Dívida Externa", None, "GLOBAL 2034", "Global 2034", "Título no exterior"),
        ("Outros", None, "NEOS NASDAQ-100? HIGH INCOME ETF", "NEOS Nasdaq-100 High Income ETF", "ETF no exterior"),
        ("Outros", None, "HBAR ? HEDERA", "Hbar - Hedera", "Ativo no exterior"),
    ],
)
def test_a_foreign_asset_without_ticker_has_the_name_in_the_line_or_else_the_code(
    security_type: str, code: str | None, line: str | None, expected: str, description: str
) -> None:
    declared = say(asset_key.create("FOREIGN", code, line), AssetType.FOREIGN, name=line)

    asset = name(declared._replace(security_type=security_type))

    assert (asset.asset_name, asset.asset_description) == (expected, description)


@pytest.mark.parametrize(
    ("code", "expected"),
    [
        ("210100", "Tesouro Selic 01/09/2028 / LFT / Tesouro Nacional"),
        ("760199", "Tesouro IPCA+ com juros semestrais 01/09/2028 / NTN-B / Tesouro Nacional"),
        ("770199", "Nome Oficial 01/09/2028 / Título público / Tesouro Nacional"),
    ],
)
def test_a_bond_has_the_name_that_the_treasury_uses_and_the_whole_maturity(code: str, expected: str) -> None:
    maturity = date(2028, 9, 1)
    declared = say(asset_key.bond(code, maturity), AssetType.GOVERNMENT_BOND, code, "NOME OFICIAL")

    asset = name(declared._replace(isin="BRSTNCLF1RI1"))

    assert text(asset) == expected
    assert (asset.maturity_date, asset.isin) == (maturity, "BRSTNCLF1RI1")


def test_a_debenture_has_the_name_of_its_issuer_or_else_the_code() -> None:
    def debenture(code: str) -> str:
        declared = say(asset_key.debenture(code), AssetType.DEBENTURE, code, "DEB")
        return text(name(declared._replace(maturity_date=date(2033, 8, 11))))

    unknown = say(asset_key.create("DEBENTURE", "DEB"), AssetType.DEBENTURE, name="DEB")

    assert debenture("RENTA5") == "Debênture Localiza / RENTA5, vence em 11/08/2033 / Localiza"
    assert debenture("BTGH18") == "Debênture BTGH18 / Vence em 11/08/2033 / "
    assert text(name(unknown)) == "Debênture não identificada /  / "


@pytest.mark.parametrize(
    ("security_type", "issuer", "expected"),
    [
        ("CDB/ RDB", "BANCO BTG PACTUAL S A", "CDB Banco BTG Pactual"),
        ("Letra Financeira", "BCO DAYCOVAL S/A", "Letra Financeira Banco Daycoval"),
        ("Outros", "BCO DAYCOVAL S/A", "Título bancário Banco Daycoval"),
    ],
)
def test_a_deposit_says_what_it_is_and_who_owes_the_money(security_type: str, issuer: str, expected: str) -> None:
    asset = name(
        say(asset_key.create("DEPOSIT", security_type), AssetType.BANK_DEPOSIT)._replace(
            security_type=security_type,
            issuer_name=issuer,
            index_code="DI1",
            index_percentage=Decimal(100),
            spread=Decimal("0.49"),
            maturity_date=date(2027, 11, 11),
        )
    )

    assert (asset.asset_name, asset.asset_description) == (expected, "DI + 0,49% a.a., vence em 11/11/2027")


@pytest.mark.parametrize(
    ("code", "line", "expected", "description"),
    [
        ("PETRI407", None, "Opção de compra Petrobras", "PETRI407, vence em 18/09/2026"),
        ("BOVAK205", None, "Opção de compra iShares Ibovespa", "BOVAK205, vence em 18/09/2026"),
        ("IBOVQ150", None, "Opção de compra Ibovespa", "IBOVQ150, vence em 18/09/2026"),
        ("82", None, "Opção de compra 82", "Vence em 18/09/2026"),
        (None, "CPMCQV85 QV85", "Opção de compra Copom", "CPMCQV85 QV85, vence em 18/09/2026"),
        (None, "Opção s/disp./Índice - IDIOPDJVF2", "Opção de compra IDI", "IDIOPDJVF2, vence em 18/09/2026"),
        (None, "PETROLEO BRASILEIRO S.A. PETR", "Opção de compra Petrobras", "Vence em 18/09/2026"),
    ],
)
def test_an_option_has_the_name_of_what_it_is_about(
    code: str | None, line: str | None, expected: str, description: str
) -> None:
    maturity = date(2026, 9, 18)
    option = say(asset_key.create("OPTION", code or line, maturity.isoformat()), AssetType.OPTION, code, line)

    asset = build(
        option.asset_key,
        option._replace(security_type="Opção de compra"),
        say(asset_key.fund(IBOVESPA_ETF), AssetType.ETF, "BOVA11"),
    )

    assert (asset.asset_name, asset.asset_description, asset.maturity_date) == (expected, description, maturity)


@pytest.mark.parametrize(
    ("code", "line", "expected", "description"),
    [
        ("DI1F28", None, "Futuro de DI", "DI1F28, vence em janeiro de 2028"),
        ("PETRPZ26", None, "Futuro de Petrobras", "PETRPZ26, vence em dezembro de 2026"),
        ("XYZH27", None, "Futuro XYZH27", "Vence em março de 2027"),
        ("WINZ2026", None, "Futuro WINZ2026", None),
        ("DI", None, "Futuro DI", None),
        ("82", "Futuro / Ibovespa - FUT IND", "Futuro de Ibovespa", None),
        (None, "Futuro / Ibovespa - FUT IND", "Futuro de Ibovespa", None),
        (None, "Futuro IBRX50 - FUT BRI", "Futuro de IBrX-50", None),
        (None, None, "Futuro não identificado", None),
    ],
)
def test_a_future_says_what_it_is_about_and_when_it_matures(
    code: str | None, line: str | None, expected: str, description: str | None
) -> None:
    asset = name(say(asset_key.create("FUTURE", code or line), AssetType.FUTURE, code, line))

    assert (asset.asset_name, asset.asset_description) == (expected, description)


@pytest.mark.parametrize(
    ("line", "expected"),
    [
        ("TERM3/PETR/281108/130726/33000167000101", "Termo Petrobras"),
        ("LFT REF / COD SELIC: 210100 / ISIN: BRSTNCLF1RW2 / 01/06/2031", "Termo Tesouro Selic 01/06/2031"),
        ("VENDA A TERMO A RECEBER - LOCALIZA RENT A CAR - RENTA5", "Termo Localiza"),
        ("PETROBRAS PN N2", "Termo Petrobras"),
        ("COMPRA A TERMO", "Termo B3"),
    ],
)
def test_a_forward_is_about_what_its_text_names_and_the_exchange_comes_last(line: str, expected: str) -> None:
    forward = say(asset_key.create("FORWARD", line), AssetType.FORWARD, name=line)

    assert name(forward._replace(issuer_cnpj=EXCHANGE)).asset_name == expected


def test_a_forward_of_a_quota_has_the_name_of_the_fund() -> None:
    forward = say(asset_key.create("FORWARD", "QUOTA"), AssetType.FORWARD, name="COMPRA DE COTAS")

    assert name(forward._replace(issuer_cnpj=IBOVESPA_ETF)).asset_name == "Termo iShares Ibovespa"


def test_a_forward_whose_code_names_nothing_shows_the_code() -> None:
    assert name(say(asset_key.create("FORWARD", "82"), AssetType.FORWARD, "82")).asset_name == "Termo 82"


@pytest.mark.parametrize(
    ("line", "expected"), [("DI1 X DOL", "Swap DI x dólar"), ("999 X 999", "Swap"), (None, "Swap")]
)
def test_a_swap_says_its_two_sides(line: str | None, expected: str) -> None:
    assert name(say(asset_key.create("SWAP", line), AssetType.SWAP, name=line)).asset_name == expected


@pytest.mark.parametrize(
    ("line", "issuer", "expected", "description"),
    [
        ("DEBENTURE", PETROBRAS, "Debênture Petrobras", "Outros ativos"),
        ("CCEPX/CORURIPE/290825", PETROBRAS, "Ccepx/Coruripe/290825", "Petrobras"),
        ("HYPERLIQUID", None, "Hyperliquid", "Outros ativos"),
        (None, PETROBRAS, "Petrobras", "Outros ativos"),
        (None, None, "Não identificado", "Outros ativos"),
    ],
)
def test_what_is_filed_as_other_keeps_its_text_and_shows_the_issuer(
    line: str | None, issuer: Cnpj | None, expected: str, description: str
) -> None:
    asset = name(say(asset_key.create("OTHER", line), AssetType.OTHER, name=line)._replace(issuer_cnpj=issuer))

    assert (asset.asset_name, asset.asset_description) == (expected, description)


@pytest.mark.parametrize(
    ("asset_type", "expected"),
    [
        (AssetType.STOCK, "Não identificado"),
        (AssetType.FUND, "Fundo não identificado"),
        (AssetType.FOREIGN, "Ativo no exterior"),
        (AssetType.DEBENTURE, "Debênture não identificada"),
        (AssetType.BANK_DEPOSIT, "Título bancário"),
        (AssetType.PRIVATE_CREDIT, "Título de crédito"),
        (AssetType.OPTION, "Opção"),
        (AssetType.FUTURE, "Futuro não identificado"),
        (AssetType.FORWARD, "Operação a termo"),
        (AssetType.SWAP, "Swap"),
        (AssetType.OTHER, "Não identificado"),
    ],
)
def test_an_asset_is_not_identified_when_the_file_says_neither_its_name_nor_its_issuer(
    asset_type: AssetType, expected: str
) -> None:
    # Seven ETFs have all of their money in a line that says 82, and another has 66 debentures without code or issuer.
    unknown = say(asset_key.create("UNKNOWN", "82"), asset_type)

    asset = name(unknown)

    assert (asset.asset_name, asset.is_identified) == (expected, False)
    assert name(unknown._replace(declared_name="PETROBRAS", issuer_cnpj=PETROBRAS)).is_identified


def test_cash_and_repos_have_a_single_line_in_every_fund() -> None:
    fixed = [
        *(asset_key.REPO, asset_key.CASH, asset_key.RECEIVABLE),
        *(asset_key.PAYABLE, asset_key.OTHER_LIABILITY, asset_key.NET_CASH),
    ]

    assert [build(key).asset_name for key in fixed] == [
        *("Operação compromissada", "Caixa", "Valores a receber"),
        *("Valores a pagar", "Outras obrigações", "Caixa e valores a liquidar"),
    ]
