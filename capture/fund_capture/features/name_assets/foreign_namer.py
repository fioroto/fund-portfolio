"""Names what is traded abroad.

Many managers write a number in the place of the name, so a ticker takes the name that the other funds give to it, and
what has no ticker is known by its code.
"""

import re

from fund_capture.features.name_assets import wording
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.features.name_assets.title_case import to_title_case
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, NamedAsset

_SHORTEST_NAME = 3
_UNNAMED_TYPE = "Outros"
_KINDS = {
    "Fundos Offshore": "fundo",
    "Bonds e Treasury": "título",
    "Título da Dívida Externa": "título",
    "Contrato Futuro": "futuro",
    "SWAP": "swap",
    "Depository Receipt no Exterior(DR)": "ação",
    "Certificado de depósito de ações": "ação",
}

#: Some managers of ETFs do not always say "ETF" in the name of a fund, as in "ISHARES GOLD TRUST".
_ETF = re.compile(
    r"\b(?:ETF|UCITS|ISHARES|SPDR|VANGUARD|INVESCO|VANECK|WISDOMTREE|KRANESHARES|DIREXION|PROSHARES|GLOBAL X|GRAYSCALE"
    r"|XTRACKERS)\b",
    re.IGNORECASE,
)

#: "COTA IGV US - ISHARES NORTH AMERICAN TECH", "OFFSHORE - ABSOLUTE HEDGE".
_LEADER = re.compile(r"^(?:COTA [A-Z]+(?: [A-Z]{2})? - |OFFSHORE - )", re.IGNORECASE)

#: Where the price of a coin comes from, as in "HYPE USD DFI".
_PRICE_SOURCE = re.compile(r"^(?P<coin>\S+ USD) [A-Z0-9]{3}$", re.IGNORECASE)

#: "... - KYG376981000 - NAV": from the ISIN on, nothing is part of the name. Nor are quantities, the currency, and what
#: tells one company from another of the same name, as in "WALT DISNEY CO/THE" and "XYLEM INC/NY".
_TRAILER = re.compile(
    r"(?:\s+-\s+(?:[A-Z]{2}[A-Z0-9]{9}[0-9](?: - .*)?|[0-9]{3,}|USD)|/(?:THE|CAN|[A-Z]{2}))$", re.IGNORECASE
)

#: "HOTEL LISBOA" in FOREIGN|HOTEL LISBOA|*** A DEFINIR ***.
_CODE_IN_KEY = re.compile(r"^FOREIGN\|(?P<code>[^|]{1,20})(?:\||$)")

#: "3ITAQUEF - I QUEBEC FIX INC SP - KYG497694441 - ITAU": code, name, ISIN and manager.
_OFFSHORE_CODE = re.compile(r"^3(?P<code>[A-Z][A-Z0-9]{3,8})(?: - (?P<name>[^-].*?))?(?: - .*)?$", re.IGNORECASE)

#: A number, a count, a field that nobody filled in, any coin, or a Brazilian fund: no fund based here trades abroad.
_PLACEHOLDER = re.compile(r"^[\d. ]+$|^OUTROS_\d+$|A DEFINIR|^CRIPTO$|\bFUNDO\b", re.IGNORECASE)

#: A single word cut at twelve letters is the broker, and not the asset.
_CUT_BROKER_NAME = re.compile(r"^[A-Z]{12}$", re.IGNORECASE)


def name_foreign(key: AssetKey, said: Declarations) -> NamedAsset:
    ticker = said.most_common(lambda declared: declared.asset_code)
    name = _find_name(ticker, said) or (None if ticker else _find_name_in_code(key))
    security_type = said.most_common(
        lambda declared: None if declared.security_type == _UNNAMED_TYPE else declared.security_type
    )
    kind = f"{_find_kind(name, security_type)} no exterior"
    maturity_date = asset_key.maturity_date(key)
    country = said.most_common(lambda declared: declared.country)
    return NamedAsset(
        key,
        AssetType.FOREIGN,
        to_title_case(name) if name else ticker or wording.capitalize(kind),
        wording.join(ticker, kind if name or ticker else "nome não informado", wording.maturity(maturity_date)),
        asset_code=ticker,
        maturity_date=maturity_date,
        country=to_title_case(country) if country else None,
        is_identified=(name or ticker) is not None,
    )


def _find_name(ticker: str | None, said: Declarations) -> str | None:
    """The most common name, among those that say "ETF" if there are any.

    Without this preference MCHI, an ETF of Chinese shares, would take the name of another ETF, which one manager gives
    to it in many funds.
    """

    def etf_name(text: str | None) -> str | None:
        name = _clean(text, ticker)
        return name if name and "ETF" in name.split(" ") else None

    return said.most_common(lambda declared: etf_name(declared.declared_name)) or said.most_common(
        lambda declared: _clean(declared.declared_name, ticker)
    )


def _find_name_in_code(key: AssetKey) -> str | None:
    """The code in the key, unless it says as little as the name. A long key has a hash in the place of it."""
    match = _CODE_IN_KEY.match(key)
    return _clean(match["code"], None) if match else None


def _clean(text: str | None, ticker: str | None) -> str | None:
    """The name inside the text, or None when the text is a number, a placeholder or the ticker again."""
    if text is None:
        return None
    name = _LEADER.sub("", _without_lost_characters(text.upper()))
    name = _TRAILER.sub("", _PRICE_SOURCE.sub(r"\g<coin>", name)).strip()
    if offshore := _OFFSHORE_CODE.match(name):
        name = offshore["name"] or offshore["code"]

    if len(name) < _SHORTEST_NAME or _PLACEHOLDER.search(name):
        return None
    if ticker is None:
        return None if _CUT_BROKER_NAME.match(name) else name
    words = name.split(" ")
    is_ticker_again = ticker in words and len(words) <= _SHORTEST_NAME
    return None if is_ticker_again or "OFFSHORE" in name else name


def _without_lost_characters(text: str) -> str:
    """The file has a question mark where the manager typed "®" or a long dash.

    As in "NASDAQ-100? HIGH INCOME" and "HBAR ? HEDERA".
    """
    return text.replace(" ? ", " - ").replace("? ", " ")


def _find_kind(name: str | None, security_type: str | None) -> str:
    if name and _ETF.search(name):
        return "ETF"
    if security_type is None:
        return "ativo"
    if security_type.startswith("Opção"):
        return "opção"
    if security_type.startswith("Ação"):
        return "ação"
    return _KINDS.get(security_type, "ativo")
