import pytest

from fund_capture.features.name_assets.title_case import to_title_case


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("BANCO DO BRASIL", "Banco do Brasil"),
        ("REDE D'OR SÃO LUIZ", "Rede D'Or São Luiz"),
        ("TRACK & FIELD CO", "Track & Field Co"),
        ("AMAZON.COM INC", "Amazon.com Inc"),
        ("AEGEA SANEAMENTO E PARTICIPAÇÕES", "Aegea Saneamento e Participações"),
    ],
)
def test_writes_names_the_way_people_do(text: str, expected: str) -> None:
    assert to_title_case(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("CSN MINERAÇÃO", "CSN Mineração"),
        ("EDP ENERGIAS DO BRASIL", "EDP Energias do Brasil"),
        ("IRB - BRASIL RESSEGUROS", "IRB - Brasil Resseguros"),
        ("AZZAS 2154", "Azzas 2154"),
        ("3R PETROLEUM", "3R Petroleum"),
        ("KINEA IPCA ABSOLUTO II", "Kinea IPCA Absoluto II"),
        ("CIA DE GAS DO CEARÁ", "Cia de Gas do Ceará"),
    ],
)
def test_keeps_acronyms_codes_and_roman_numerals_in_capitals(text: str, expected: str) -> None:
    assert to_title_case(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("ISHARES MSCI CHINA ETF", "iShares MSCI China ETF"),
        ("VANECK SEMICONDUCTOR ETF", "VanEck Semiconductor ETF"),
        ("KRANESHARES CSI CHINA INTERNET ETF", "KraneShares CSI China Internet ETF"),
    ],
)
def test_knows_how_the_brands_of_funds_are_written(text: str, expected: str) -> None:
    assert to_title_case(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("LOCALIZA RENT A CAR", "Localiza Rent a Car"),
        ("NU HOLDINGS LTD - CLASS A", "Nu Holdings Ltd - Class A"),
        ("BRADESPAR A", "Bradespar A"),
    ],
)
def test_tells_the_article_from_the_letter_of_a_class(text: str, expected: str) -> None:
    assert to_title_case(text) == expected


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("CIA SIDERURGICA NACIONAL", "Cia Siderúrgica Nacional"),
        ("CEMIG GERACAO E TRANSMISSAO", "Cemig Geração e Transmissão"),
        ("ALVORADA PARTICIPACOES", "Alvorada Participações"),
        ("CAIXA ECONOMICA FEDERAL", "Caixa Econômica Federal"),
        ("BANK OF AMERICA", "Bank of America"),
    ],
)
def test_puts_back_the_accents_that_the_file_lost(text: str, expected: str) -> None:
    assert to_title_case(text) == expected
