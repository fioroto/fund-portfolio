import pytest

from fund_capture.features.name_assets import company_name


@pytest.mark.parametrize(
    ("share_name", "expected"),
    [
        ("BRASIL ON EJ NM", "BRASIL"),
        ("PETROBRAS PN EDJ N2", "PETROBRAS"),
        ("BTGP BANCO UNT N2", "BTGP BANCO"),
        ("LILLY DRN", "LILLY"),
        ("ISHARES US FI BDR ETF", "ISHARES US FI"),
        ("AZZAS 2154 ON NM", "AZZAS 2154"),
        ("AMAZON DRN", "AMAZON"),
        ("ALLDON", None),
    ],
)
def test_the_exchange_adds_the_class_and_the_market_to_the_short_name(share_name: str, expected: str | None) -> None:
    assert company_name.from_share_name(share_name) == expected


@pytest.mark.parametrize(
    ("trade_name", "legal_name", "short_name", "expected"),
    [
        ("DROGASIL SA", "RAIA DROGASIL S.A.", "RAIADROGASIL", "Raia Drogasil"),
        ("BANCO DO BRASIL S.A.", "BCO BRASIL S.A.", "BRASIL", "Banco do Brasil"),
        ("CSN MINERAÇÃO S.A.", "CSN MINERAÇÃO S.A.", "CSNMINERACAO", "CSN Mineração"),
        ("CIA SIDERURGICA NACIONAL", "CIA SIDERURGICA NACIONAL", "SID NACIONAL", "Cia Siderúrgica Nacional"),
        ("BB SEGURIDADE", "BB SEGURIDADE PARTICIPAÇÕES S.A.", "BBSEGURIDADE", "BB Seguridade"),
        ("PÃO DE AÇÚCAR", "CIA BRASILEIRA DE DISTRIBUICAO", "P.ACUCAR-CBD", "Pão de Açúcar"),
        ("C&A MODAS LTDA", "C&A Modas S.A.", "CEA MODAS", "C&A Modas"),
        ("ROMI S.A.", "ROMI S.A.", "INDS ROMI", "Romi"),
        ("PETRORECÔNCAVO S.A.", "PETRORECÔNCAVO S.A.", "PETRORECSA", "Petrorecôncavo"),
    ],
)
def test_of_two_names_at_cvm_the_one_that_agrees_with_the_exchange_wins(
    trade_name: str, legal_name: str, short_name: str, expected: str
) -> None:
    assert company_name.choose(trade_name, legal_name, [short_name]) == expected


@pytest.mark.parametrize(
    ("legal_name", "short_name", "expected"),
    [
        ("VAMOS LOCAÇÃO DE CAMINHÕES, MÁQUINAS E EQUIPAMENTOS S.A.", "VAMOS", "Vamos"),
        ("HAPVIDA PARTICIPAÇÕES E INVESTIMENTOS S.A.", "HAPVIDA", "Hapvida"),
        ("EZ TEC EMPREEND. E PARTICIPAÇÕES S.A.", "EZTEC", "EZ Tec"),
    ],
)
def test_a_long_name_stops_where_the_exchange_stops(legal_name: str, short_name: str, expected: str) -> None:
    assert company_name.choose(legal_name, legal_name, [short_name]) == expected


def test_while_the_short_name_changes_the_one_that_agrees_with_cvm_wins() -> None:
    name = "IRANI PAPEL E EMBALAGEM S.A."

    assert company_name.choose(name, name, ["CELUL IRANI", "IRANI"]) == "Irani"
    assert company_name.choose(name, name, ["CELUL IRANI"]) == "Celul Irani"


def test_a_cut_that_leaves_fewer_than_five_letters_is_not_made() -> None:
    assert company_name.choose(None, "TIM PARTICIPAÇÕES S.A.", ["TIM"]) == "TIM Participações"


def test_when_no_name_at_cvm_agrees_the_one_of_the_exchange_is_used() -> None:
    assert company_name.choose("GOL LINHAS AEREAS", "GOL S.A.", ["AZUL NOVO"]) == "Azul Novo"


@pytest.mark.parametrize(
    ("trade_name", "legal_name", "expected"),
    [
        ("LOCALIZA", "LOCALIZA RENT A CAR S.A.", "Localiza"),
        ("PRIO FORTE", "PRIO FORTE S.A.", "Prio Forte"),
        ("NOME ANTIGO", "BRK AMBIENTAL PARTICIPAÇÕES S.A.", "BRK Ambiental Participações"),
        (None, "AEGEA SANEAMENTO E PARTICIPAÇÕES S.A.", "Aegea Saneamento e Participações"),
    ],
)
def test_without_shares_the_trade_name_is_used_only_if_it_shortens_the_legal_one(
    trade_name: str | None, legal_name: str, expected: str
) -> None:
    assert company_name.choose(trade_name, legal_name) == expected


@pytest.mark.parametrize(
    ("name", "expected"),
    [
        ("BCO DAYCOVAL S/A", "BANCO DAYCOVAL"),
        ("OI S.A. - EM RECUPERAÇÃO JUDICIAL", "OI"),
        ("BANCO INBURSA S", "BANCO INBURSA"),
        ("COSAN S.A.1", "COSAN"),
        ("NOVA TRANSPORTADORA DO SUDESTE S/A - NTS", "NOVA TRANSPORTADORA DO SUDESTE"),
        ("RANDON S.A. IMPLEMENTOS E PARTICIPAÇÕES", "RANDON"),
        ("S A USINA CORURIPE ACUCAR E ALCOOL", "USINA CORURIPE ACUCAR E ALCOOL"),
        ("DELGA INDUSTRIA E COMERCIO LTDA", "DELGA INDUSTRIA E COMERCIO"),
        ("P.ACUCAR-CBD", "P.ACUCAR-CBD"),
    ],
)
def test_drops_what_the_company_is_in_law(name: str, expected: str) -> None:
    assert company_name.without_legal_form(name) == expected


def test_two_spellings_of_a_name_have_the_same_key() -> None:
    assert company_name.to_key("CIA. SANEAMENTO BÁSICO S.A.") == company_name.to_key("Companhia Saneamento Basico S/A")
