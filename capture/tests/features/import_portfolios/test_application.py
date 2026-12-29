from decimal import Decimal

import pytest

from fund_capture.features.import_portfolios.application import Application, parse_application, signed
from fund_capture.shared.cvm_files import InvalidFileError


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        # Every value of TP_APLIC in the files from November 2025 to November 2026.
        ("Ações", Application.SHARE),
        ("Ações e outros TVM cedidos em empréstimo", Application.SHARE),
        ("Brazilian Depository Receipt - BDR", Application.SHARE),
        ("Certificado ou recibo de depósito de valores mobiliários", Application.SHARE),
        ("Compras a termo a receber", Application.FORWARD),
        ("Cotas de Fundos", Application.FUND_QUOTA),
        ("Cotas de fundos de investimento - Instrução Nº 409", Application.FUND_QUOTA),
        ("Cotas de fundos de renda fixa", Application.FUND_QUOTA),
        ("Cotas de fundos de renda variável", Application.FUND_QUOTA),
        ("Debêntures", Application.DEBENTURE),
        ("Debêntures conversíveis", Application.DEBENTURE),
        ("Debêntures simples", Application.DEBENTURE),
        ("Depósitos a prazo e outros títulos de IF", Application.DEPOSIT),
        ("DIFERENCIAL DE SWAP A PAGAR", Application.SWAP_PAYABLE),
        ("DIFERENCIAL DE SWAP A RECEBER", Application.SWAP_RECEIVABLE),
        ("Disponibilidades", Application.CASH),
        ("Investimento no Exterior", Application.FOREIGN),
        ("Mercado Futuro - Posições compradas", Application.BOUGHT_FUTURE),
        ("Mercado Futuro - Posições vendidas", Application.SOLD_FUTURE),
        ("Obrigações por ações e outros TVM recebidos em empréstimo", Application.BORROWED_SHARE),
        ("Obrigações por compra a termo a pagar", Application.FORWARD_OBLIGATION),
        ("Obrigações por venda a termo a entregar", Application.FORWARD_OBLIGATION),
        ("Opções - Posições lançadas", Application.WRITTEN_OPTION),
        ("Opções - Posições titulares", Application.BOUGHT_OPTION),
        ("Operações Compromissadas", Application.REPO),
        ("Outras aplicações", Application.OTHER),
        ("Outras operações passivas e exigibilidades", Application.OTHER_LIABILITY),
        ("Outros valores mobiliários ofertados privadamente", Application.CREDIT),
        ("Outros valores mobiliários registrados na CVM objeto de oferta pública", Application.CREDIT),
        ("Títulos de Crédito Privado", Application.CREDIT),
        ("Títulos ligados ao agronegócio", Application.CREDIT),
        ("Títulos Públicos", Application.GOVERNMENT_BOND),
        ("Valores a pagar", Application.PAYABLE),
        ("Valores a receber", Application.RECEIVABLE),
        ("Vendas a termo a receber", Application.FORWARD),
        ("Obrigações de um tipo que ainda não existe", Application.OTHER_LIABILITY),
    ],
)
def test_recognises_every_group_of_positions(text: str, expected: Application) -> None:
    assert parse_application(text) is expected


@pytest.mark.parametrize("text", ["Um tipo que ainda não existe", ""])
def test_refuses_a_group_that_does_not_exist_yet(text: str) -> None:
    with pytest.raises(InvalidFileError):
        parse_application(text)


@pytest.mark.parametrize(
    ("application", "value", "expected"),
    [
        (Application.SHARE, 10, 10),
        (Application.SHARE, -10, -10),
        (Application.PAYABLE, 10, -10),
        (Application.PAYABLE, -10, -10),
        (Application.OTHER_LIABILITY, 10, -10),
        (Application.BORROWED_SHARE, 10, -10),
        (Application.FORWARD_OBLIGATION, 10, -10),
        (Application.BOUGHT_OPTION, -10, 10),
        (Application.WRITTEN_OPTION, 10, -10),
        (Application.SWAP_RECEIVABLE, 10, 10),
        (Application.SWAP_PAYABLE, 10, -10),
        (Application.BOUGHT_FUTURE, -10, -10),
        (Application.SOLD_FUTURE, 10, 10),
    ],
)
def test_liabilities_subtract_even_when_the_file_shows_them_positive(
    application: Application, value: int, expected: int
) -> None:
    assert signed(application, Decimal(value)) == expected
