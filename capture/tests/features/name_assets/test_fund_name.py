import pytest

from fund_capture.features.name_assets.fund_name import without_legal_part


@pytest.mark.parametrize(
    ("name", "expected"),
    [
        ("ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA", "iShares Ibovespa"),
        ("IT NOW IFNC FUNDO DE ÍNDICE", "It Now IFNC"),
        (
            "INDEX S&P 500 FUTURES USD-BRLCLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA",
            "Index S&P 500 Futures USD-BRL",
        ),
        (
            "FUNDO DE INVESTIMENTO EM DIREITOS CREDITÓRIOS DA INDÚSTRIA EXODUS INSTITUCIONAL RESPONS. LIMITADA",
            "Indústria Exodus Institucional",
        ),
        (
            "KANOA CAPITAL I FUNDO DE INVESTIMENTO EM PARTICIPAÇÕES MULTIESTRATÉGIA - RESPONSABILIDADE LIMITAD",
            "Kanoa Capital I Multiestratégia",
        ),
        (
            "PLANNER REDWOOD FUNDO DE INVESTIMENTO RENDA FIXA LONGO PRAZO RESPOSABILIDADE LIMITADA",
            "Planner Redwood Renda Fixa Longo Prazo",
        ),
        ("DEVLET FIDC MULTISSETORIAL DE RESPONSABILIDADE ILIMITADA", "Devlet Multissetorial"),
        (
            "IRRIGA BRASIL FUNDO DE INVESTIMENTO NAS CADEIAS PRODUTIVAS AGROINDUSTRIAIS (FIAGRO) - RESPONSABILIDA",
            "Irriga Brasil",
        ),
        (
            "INTER INFRA MASTER FIF INCENTIV DE INVESTIMENTO EM INFRA RENDA FIXA CRÉD PRIV RESP LIMITADA",
            "Inter Infra Master Infra Renda Fixa Créd Priv",
        ),
        (
            "ARX BLANC FI FINANCEIRO RENDA FIXA INVESTIMENTO EM INFRAESTRUTURA - RESPONSABILIDADE LIMITADA",
            "ARX Blanc Renda Fixa Infraestrutura",
        ),
        (
            "CLASSE A DA INVESTO ETF SOLACTIVE GOLD SPOT INDEX DE FUNDO DE ÍNDICE",
            "Investo ETF Solactive Gold Spot Index",
        ),
        (
            "KINEA RENDIMENTOS IMOBILIÁRIOS FUNDO DE INVESTIMENTO IMOBILIÁRIO - RESPONSABILIDADE LIMITADA",
            "Kinea Rendimentos Imobiliários",
        ),
        ("3 ILHAS MASTER FUNDO DE INVESTIMENTO EM AÇÕES", "3 Ilhas Master Ações"),
        (
            "ARX DENALI FUNDO DE INVESTIMENTO FINANCEIRO RENDA FIXA CRÉDITO PRIVADO",
            "ARX Denali Renda Fixa Crédito Privado",
        ),
    ],
)
def test_drops_what_the_law_calls_a_fund(name: str, expected: str) -> None:
    assert without_legal_part(name) == expected


def test_keeps_what_tells_one_fund_from_another() -> None:
    name = "BNY MELLON ARX LIQUIDEZ FUNDO DE INVESTIMENTO EM COTAS DE FUNDOS DE INVESTIMENTO RENDA FIXA"

    assert without_legal_part(f"{name} III") != without_legal_part(f"{name} IV")


def test_a_name_that_is_only_legal_words_stays_whole() -> None:
    assert without_legal_part("FUNDO DE INVESTIMENTO") == "Fundo de Investimento"
