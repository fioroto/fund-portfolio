"""Names options, futures, forwards and swaps after what they are about."""

import re

from fund_capture.features.name_assets import free_text, wording
from fund_capture.features.name_assets.bond_namer import find_bond
from fund_capture.features.name_assets.company_directory import ISSUER_CODE_LENGTH, CompanyDirectory
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.features.name_assets.fund_directory import FundDirectory
from fund_capture.features.name_assets.fund_name import without_legal_part
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, NamedAsset

_MONTH_CODE_LENGTH = 3
_OTHER_INDEX = "999"

#: The letter of each month in the code of a future, from January to December.
_MONTH_LETTERS = "FGHJKMNQUVXZ"

_FUTURE_UNDERLYINGS = {
    "DI1": "DI",
    "DAP": "cupom de IPCA",
    "DDI": "cupom cambial",
    "DOL": "dólar",
    "WDO": "dólar",
    "IND": "Ibovespa",
    "WIN": "Ibovespa",
    "BRI": "IBrX-50",
    "ISP": "S&P 500",
    "WSP": "S&P 500",
    "T10": "Treasury de 10 anos",
    "BIT": "bitcoin",
    "GLD": "ouro",
    "BGI": "boi gordo",
    "CCM": "milho",
    "ICF": "café",
    "SJC": "soja",
    "EUP": "euro",
    "GBR": "libra",
    "JAP": "iene",
    "AUS": "dólar australiano",
    "CAN": "dólar canadense",
    "CNH": "iuan",
    "MEX": "peso mexicano",
    "SWI": "franco suíço",
    "ESX": "Euro Stoxx 50",
    "VIX": "VIX",
    "SCS": "swap cambial",
}
_OPTION_INDEXES = {
    "CPM": "Copom",
    "IDI": "IDI",
    "DOL": "dólar",
    "IBOV": "Ibovespa",
    "BOVESPA": "Ibovespa",
    "ISP": "S&P 500",
}
_SWAP_INDEXES = {
    "DI1": "DI",
    "DOL": "dólar",
    "PRE": "prefixado",
    "IAP": "IPCA",
    "IGM": "IGP-M",
    _OTHER_INDEX: "outro índice",
}

#: "Opção s/disp./Índice - IDIOPDFVDD", "FV84 - Opcao de Compra". In some files the accents are gone.
_OPTION_WORDS = re.compile(r"^OP.{1,2}O (?:S/DISP\./.*|DE COPOM) - | - OP.{1,2}O DE (?:COMPRA|VENDA)$", re.IGNORECASE)

#: "CPMCQV84 QV84" is about the next decision on interest rates, and "OPD IDI/NVF1" about the index of the DI rate.
_INDEX_IN_TEXT = re.compile(r"\b(?:CPM|IDI|DOL|IBOV|BOVESPA|ISP)", re.IGNORECASE)

#: DI1F28, PETRPZ26: what is traded, the letter of the month and the year.
_CONTRACT_CODE = re.compile(r"^(?P<underlying>.+)(?P<month>[FGHJKMNQUVXZ])(?P<year>[0-9]{2})$")

#: "Futuro / Ibovespa - FUT IND".
_CONTRACT_IN_TEXT = re.compile(r"\bFUT (?P<contract>[A-Z0-9]{3})$", re.IGNORECASE)

#: "LFT REF / COD SELIC: 210100 / ISIN: BRSTNCLF1RW2 / 01/06/2031", "COMPRA A TERMO A RECEBER - MF SECRETARIA DO TESOURO
#: NACIONAL - 760199".
_BOND_IN_TEXT = re.compile(r"(?:COD SELIC: | - )(?P<code>\d{6})\b", re.IGNORECASE)

#: "TERM3/BPAN/160217/230226/59285411000113", "VENDA A TERMO A RECEBER - RUMO S.A - RUMOB5".
_CODE_IN_TEXT = re.compile(
    r"^(?:TERM\d|DEB[A-Z0-9])/(?P<issuer>[A-Z0-9]{4})/| - (?P<asset>[A-Z]{4}[A-Z0-9]{2})$", re.IGNORECASE
)


class DerivativeNamer:
    def __init__(self, companies: CompanyDirectory, funds: FundDirectory) -> None:
        self._companies = companies
        self._funds = funds

    def name_option(self, key: AssetKey, said: Declarations) -> NamedAsset:
        kind = said.most_common(lambda declared: declared.security_type) or "Opção"
        code = said.most_common(lambda declared: declared.asset_code)
        declared_name = said.most_common(lambda declared: declared.declared_name)
        text = None if declared_name is None else _OPTION_WORDS.sub("", declared_name)
        underlying = (self._find_underlying(code) if code else None) or (_find_index(text) if text else None)
        name = underlying or code or (self._name_by_text(text) if text else None)
        maturity_date = asset_key.maturity_date(key)
        return NamedAsset(
            key,
            AssetType.OPTION,
            f"{kind} {name}" if name else kind,
            wording.join((code or text) if underlying else None, wording.maturity(maturity_date)),
            asset_code=code,
            isin=said.most_common(lambda declared: declared.isin),
            maturity_date=maturity_date,
            is_identified=name is not None,
        )

    def name_future(self, key: AssetKey, said: Declarations) -> NamedAsset:
        code = said.most_common(lambda declared: declared.asset_code)
        contract = _CONTRACT_CODE.match(code) if code else None
        if code is None or contract is None:
            return _name_future_by_text(key, code, said.most_common(lambda declared: declared.declared_name) or code)

        is_about_a_share = len(code) > ISSUER_CODE_LENGTH + _MONTH_CODE_LENGTH
        underlying = _FUTURE_UNDERLYINGS.get(contract["underlying"]) or (
            self._find_underlying(code) if is_about_a_share else None
        )
        return NamedAsset(
            key,
            AssetType.FUTURE,
            f"Futuro de {underlying}" if underlying else f"Futuro {code}",
            wording.join(code if underlying else None, _describe_month(contract)),
            asset_code=code,
            isin=said.most_common(lambda declared: declared.isin),
        )

    def name_forward(self, key: AssetKey, said: Declarations) -> NamedAsset:
        code = said.most_common(lambda declared: declared.asset_code)
        name = self._find_underlying(code) or code if code else self._find_forward_underlying(said)
        return NamedAsset(
            key,
            AssetType.FORWARD,
            f"Termo {name}" if name else "Operação a termo",
            wording.join(code, "operação a termo") if name else None,
            asset_code=code,
            is_identified=name is not None,
        )

    def _find_forward_underlying(self, said: Declarations) -> str | None:
        """The code or the name in the text comes first.

        The issuer comes last: some managers write the exchange there, since it stands between the two sides.
        """
        issuer = self._companies.find_issuer(said)
        text = said.most_common(lambda declared: declared.declared_name)
        if text is None:
            return issuer.name if issuer else None

        bond = _BOND_IN_TEXT.search(text)
        if bond and (bond_name := find_bond(bond["code"], free_text.find_date(text))):
            return bond_name
        match = _CODE_IN_TEXT.search(text)
        code = (match["issuer"] or match["asset"]) if match else None
        if code and (underlying := self._find_underlying(code)):
            return underlying
        cnpj = said.most_common(lambda declared: declared.issuer_cnpj)
        if owner := (self._funds.find_by_cnpj(cnpj) if cnpj else None) or self._companies.find_by_name(text):
            return owner.name
        if code or issuer:
            return code or (issuer.name if issuer else None)
        return None if "A TERMO" in text.upper() else _name_underlying(text)

    def _find_underlying(self, code: str) -> str | None:
        """The first four letters of an option are those of the share: PETRI407 is about PETR4."""
        if index := _find_index(code):
            return index
        owner = self._companies.find_by_code(code) or self._funds.find_by_ticker(code)
        return owner.name if owner else None

    def _name_by_text(self, text: str) -> str:
        company = self._companies.find_by_name(text)
        return company.name if company else _name_underlying(text)


def name_swap(key: AssetKey, said: Declarations) -> NamedAsset:
    text = said.most_common(lambda declared: declared.declared_name)
    sides = [side.strip() for side in text.split(" X ")] if text else []
    if all(side == _OTHER_INDEX for side in sides):
        return NamedAsset(key, AssetType.SWAP, "Swap", is_identified=False)
    return NamedAsset(key, AssetType.SWAP, f"Swap {' x '.join(_SWAP_INDEXES.get(side, side) for side in sides)}")


def _name_future_by_text(key: AssetKey, code: str | None, text: str | None) -> NamedAsset:
    """Without a code of the exchange, or with something else in its place, the text says what the future is about."""
    match = _CONTRACT_IN_TEXT.search(text) if text else None
    if match and match["contract"] in _FUTURE_UNDERLYINGS:
        name = f"de {_FUTURE_UNDERLYINGS[match['contract']]}"
    else:
        name = free_text.to_name(text) if text else "não identificado"
    return NamedAsset(key, AssetType.FUTURE, f"Futuro {name}", asset_code=code, is_identified=text is not None)


def _find_index(text: str) -> str | None:
    match = _INDEX_IN_TEXT.search(text)
    return _OPTION_INDEXES[match[0].upper()] if match else None


def _name_underlying(text: str) -> str:
    return without_legal_part(text) if "FUNDO" in text.upper() else free_text.to_name(text)


def _describe_month(contract: re.Match[str]) -> str:
    """DI1F28 matures in January 2028."""
    return wording.maturity_month(2000 + int(contract["year"]), _MONTH_LETTERS.index(contract["month"]) + 1)
