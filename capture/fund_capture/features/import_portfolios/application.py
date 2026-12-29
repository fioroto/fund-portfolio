"""How each group of positions (TP_APLIC) is recognised and enters the sum of the portfolio."""

from decimal import Decimal
from enum import StrEnum, auto

from fund_capture.shared.cvm_files import InvalidFileError


class Application(StrEnum):
    """The group under which a manager files a position."""

    GOVERNMENT_BOND = auto()
    REPO = auto()
    SHARE = auto()
    BORROWED_SHARE = auto()
    DEBENTURE = auto()
    FOREIGN = auto()
    FUND_QUOTA = auto()
    SWAP_RECEIVABLE = auto()
    SWAP_PAYABLE = auto()
    BOUGHT_OPTION = auto()
    WRITTEN_OPTION = auto()
    BOUGHT_FUTURE = auto()
    SOLD_FUTURE = auto()
    FORWARD = auto()
    FORWARD_OBLIGATION = auto()
    DEPOSIT = auto()
    CREDIT = auto()
    CASH = auto()
    RECEIVABLE = auto()
    PAYABLE = auto()
    OTHER = auto()
    OTHER_LIABILITY = auto()


FUTURES = frozenset({Application.BOUGHT_FUTURE, Application.SOLD_FUTURE})
SWAPS = frozenset({Application.SWAP_RECEIVABLE, Application.SWAP_PAYABLE})

#: On the other side of the asset, such as a borrowed share or a written option.
SHORT_POSITIONS = frozenset({Application.BORROWED_SHARE, Application.WRITTEN_OPTION, Application.SOLD_FUTURE})

_ALWAYS_ADD = frozenset({Application.SWAP_RECEIVABLE, Application.BOUGHT_OPTION})
_ALWAYS_SUBTRACT = frozenset(
    {
        Application.SWAP_PAYABLE,
        Application.WRITTEN_OPTION,
        Application.BORROWED_SHARE,
        Application.FORWARD_OBLIGATION,
        Application.PAYABLE,
        Application.OTHER_LIABILITY,
    }
)

#: The first prefix that matches wins.
_PREFIXES = [
    (prefix.upper(), application)
    for prefix, application in [
        ("Títulos Públicos", Application.GOVERNMENT_BOND),
        ("Operações Compromissadas", Application.REPO),
        ("Ações", Application.SHARE),
        ("Certificado ou recibo de depósito", Application.SHARE),
        ("Brazilian Depository Receipt", Application.SHARE),
        ("Obrigações por ações", Application.BORROWED_SHARE),
        ("Debêntures", Application.DEBENTURE),
        ("Investimento no Exterior", Application.FOREIGN),
        ("Cotas de ", Application.FUND_QUOTA),
        ("DIFERENCIAL DE SWAP A PAGAR", Application.SWAP_PAYABLE),
        ("DIFERENCIAL DE SWAP", Application.SWAP_RECEIVABLE),
        ("Opções - Posições titulares", Application.BOUGHT_OPTION),
        ("Opções", Application.WRITTEN_OPTION),
        ("Mercado Futuro - Posições vendidas", Application.SOLD_FUTURE),
        ("Mercado Futuro", Application.BOUGHT_FUTURE),
        ("Compras a termo", Application.FORWARD),
        ("Vendas a termo", Application.FORWARD),
        ("Obrigações por compra a termo", Application.FORWARD_OBLIGATION),
        ("Obrigações por venda a termo", Application.FORWARD_OBLIGATION),
        ("Depósitos a prazo", Application.DEPOSIT),
        ("Títulos de Crédito Privado", Application.CREDIT),
        ("Títulos ligados ao agronegócio", Application.CREDIT),
        ("Outros valores mobiliários", Application.CREDIT),
        ("Disponibilidades", Application.CASH),
        ("Valores a receber", Application.RECEIVABLE),
        ("Valores a pagar", Application.PAYABLE),
        ("Outras operações passivas", Application.OTHER_LIABILITY),
        ("Obriga", Application.OTHER_LIABILITY),
        ("Outras aplicações", Application.OTHER),
    ]
]


def parse_application(text: str) -> Application:
    """Refuses a group that is new: without knowing if it adds or subtracts, a debt could enter the sum as an asset."""
    upper = text.upper()
    for prefix, application in _PREFIXES:
        if upper.startswith(prefix):
            return application
    raise InvalidFileError(f"The group of positions '{text}' is not known.")


def signed(application: Application, value: Decimal) -> Decimal:
    """The value as it enters the sum.

    Liabilities come positive in the file and subtract from the portfolio. Futures come with the sign of the day's
    adjustment.
    """
    if application in _ALWAYS_ADD:
        return abs(value)
    if application in _ALWAYS_SUBTRACT:
        return -abs(value)
    return value
