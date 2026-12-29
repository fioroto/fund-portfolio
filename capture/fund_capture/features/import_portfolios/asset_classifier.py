"""Finds out which asset a line is about, so that the same asset gets the same key in every fund."""

import re
from collections.abc import Mapping, Set
from decimal import Decimal

from fund_capture.features.import_portfolios import derivative_code
from fund_capture.features.import_portfolios.application import SHORT_POSITIONS, Application, signed
from fund_capture.features.import_portfolios.records import CdaAsset, CdaLine, IdentifiedAsset, Position
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Delivery
from fund_capture.shared.numbers import round_half_up

_WARRANT = "Bônus de subscrição"
_SHARE_TYPES = {
    "Certificado de depósito de ações": AssetType.UNIT,
    "Recibo de depósito de ações": AssetType.UNIT,
    "Recibo de subscrição": AssetType.SUBSCRIPTION_RIGHT,
    _WARRANT: AssetType.SUBSCRIPTION_RIGHT,
    "Fundos de Índice": AssetType.ETF,
    "FI Imobiliário": AssetType.FUND,
    "Cotas de fundos": AssetType.FUND,
    "Fundo de Investimento e de Cotas": AssetType.FUND,
}
_FOREIGN_WITH_MATURITY = frozenset({"Bonds e Treasury", "Título da Dívida Externa", "Contrato Futuro", "SWAP"})
_WITHOUT_QUANTITY = frozenset({AssetType.REPO, AssetType.CASH, AssetType.RECEIVABLE, AssetType.PAYABLE, AssetType.SWAP})

#: PETR4, BPAC11, M1TA34. The code may be in the middle of a text ("Ações - WEGE3").
_TICKER = re.compile(r"(?<![A-Z0-9])(?P<ticker>[A-Z][A-Z0-9]{3}\d{1,2})[TF]?(?![A-Z0-9])")

#: BOVA11, HGLG13. A fund never trades as PETR4 or AURA33, even when a manager files a quota with the CNPJ of that
#: company.
_QUOTA_TICKER = re.compile(r"^.{4}[12]\d?$")
_DEBENTURE_CODE = re.compile(r"(?<![A-Z0-9])[A-Z][A-Z0-9]{3}[A-Z0-9]\d(?![A-Z0-9])")

#: IAU, IAU US, IAU US EQUITY, and BRK/B for the class B shares of BRK.
_FOREIGN_EXCHANGES = "US|LN|UN|UW|UP|UQ|SW|GR|IM|CN|HK"
_FOREIGN_TICKER = re.compile(
    rf"^(?P<ticker>[A-Z]{{1,5}}(?:/[A-Z]{{1,2}})?)(?:[ .]+(?:{_FOREIGN_EXCHANGES})(?: EQUITY)?)?$"
)
_FOREIGN_TICKER_IN_NAME = re.compile(
    rf"^(?P<ticker>[A-Z]{{1,5}}(?:/[A-Z]{{1,2}})?) (?:{_FOREIGN_EXCHANGES})(?: EQUITY)?(?: - (?P<name>.+))?$",
    re.IGNORECASE,
)
_TRAILING_NUMBER = re.compile(r"\s*-\s*(?P<number>\d[\d.]*(?:,\d+)?)$")


class AssetClassifier:
    def __init__(self, funds: Mapping[Cnpj, Delivery], held_funds: Set[Cnpj]) -> None:
        """``funds`` delivered in the month.

        ``held_funds`` appear inside other funds, including those that deliver elsewhere, such as FIIs.
        """
        self._funds = funds
        self._held_funds = held_funds
        self._identified: dict[tuple[CdaAsset, bool, Decimal | None], IdentifiedAsset] = {}

    def classify(self, line: CdaLine) -> Position:
        application = line.asset.application

        # Besides the description, the answer depends only on these two.
        is_own_issuer = line.fund == line.asset.issuer_cnpj
        quantity = line.quantity if application is Application.FOREIGN else None
        key = (line.asset, is_own_issuer, quantity)
        asset = self._identified.get(key)
        if asset is None:
            asset = self._identify(line.asset, is_own_issuer, quantity)
            if application in SHORT_POSITIONS:
                asset = asset._replace(key=asset_key.to_short(asset.key))
            self._identified[key] = asset
        return Position(
            asset,
            application,
            signed(application, line.market_value),
            None if asset.type in _WITHOUT_QUANTITY else line.quantity or None,
            None if line.asset.security_type == _WARRANT else line.asset.issuer_cnpj,
        )

    def _identify(self, line: CdaAsset, is_own_issuer: bool, quantity: Decimal | None) -> IdentifiedAsset:
        match line.application:
            case Application.GOVERNMENT_BOND:
                return _government_bond(line)
            case Application.REPO:
                return IdentifiedAsset(asset_key.REPO, AssetType.REPO)
            case Application.FOREIGN:
                return _foreign(line, quantity)
            case Application.FUND_QUOTA:
                return self._fund_quota(line)
            case Application.DEBENTURE:
                return _debenture(line)
            case Application.SWAP_RECEIVABLE | Application.SWAP_PAYABLE:
                key = asset_key.create("SWAP", line.code, line.description)
                return IdentifiedAsset(key, AssetType.SWAP, name=line.description)
            case Application.BOUGHT_OPTION | Application.WRITTEN_OPTION:
                return _option(line)
            case Application.BOUGHT_FUTURE | Application.SOLD_FUTURE:
                return _future(line)
            case Application.FORWARD:
                return _derivative("FORWARD", AssetType.FORWARD, line)
            case Application.FORWARD_OBLIGATION:
                return _derivative("FORWARD_OBLIGATION", AssetType.FORWARD, line)
            case Application.DEPOSIT:
                return _credit("DEPOSIT", AssetType.BANK_DEPOSIT, line)
            case Application.CASH:
                return IdentifiedAsset(asset_key.CASH, AssetType.CASH)
            case Application.RECEIVABLE:
                return IdentifiedAsset(asset_key.RECEIVABLE, AssetType.RECEIVABLE)
            case Application.PAYABLE:
                return IdentifiedAsset(asset_key.PAYABLE, AssetType.PAYABLE)
            case Application.OTHER_LIABILITY:
                return IdentifiedAsset(asset_key.OTHER_LIABILITY, AssetType.PAYABLE, name=line.description)
            case _:
                return self._identify_by_security_type(line, is_own_issuer)

    def _identify_by_security_type(self, line: CdaAsset, is_own_issuer: bool) -> IdentifiedAsset:
        """Lent assets, credit and "other" mix every type of asset, so the type of the security decides."""
        if share_type := _share_type(line.security_type):
            return self._share(line, share_type, is_own_issuer)
        if line.security_type.startswith("Debênture"):
            return _debenture(line)
        if line.application in (Application.SHARE, Application.BORROWED_SHARE):
            return self._share(line, AssetType.STOCK, is_own_issuer)
        if line.application is Application.CREDIT:
            return _credit("CREDIT", AssetType.PRIVATE_CREDIT, line)
        key = asset_key.create("OTHER", line.description or line.security_type, line.issuer_cnpj)
        return IdentifiedAsset(key, AssetType.OTHER, name=line.description)

    def _share(self, line: CdaAsset, asset_type: AssetType, is_own_issuer: bool) -> IdentifiedAsset:
        """Everything traded on the exchange has the same kind of key, because managers disagree about the type.

        The same unit appears as a common share, for instance. Only the code can be trusted.
        """
        ticker = _find_ticker(line.code) or _find_ticker(line.description)
        if line.issuer_cnpj and self._is_quota(line.issuer_cnpj, ticker, is_own_issuer):
            return self._fund(line.issuer_cnpj, line)._replace(code=ticker)
        if ticker:
            return IdentifiedAsset(asset_key.equity(ticker), asset_type, ticker, line.description)
        if foreign := _find_foreign_ticker(line.description):
            return foreign
        key = asset_key.create("EQUITY", line.code, line.description, line.issuer_cnpj)
        return IdentifiedAsset(key, asset_type, name=line.description)

    def _is_quota(self, issuer: Cnpj, ticker: str | None, is_own_issuer: bool) -> bool:
        """The CNPJ of the issuer tells a quota from a share.

        A fund does not hold itself: the ones that invest in companies sometimes write their own CNPJ next to the
        shares.
        """
        return (
            not is_own_issuer
            and (ticker is None or _QUOTA_TICKER.match(ticker) is not None)
            and (issuer in self._funds or issuer in self._held_funds)
        )

    def _fund_quota(self, line: CdaAsset) -> IdentifiedAsset:
        if line.issuer_cnpj:
            return self._fund(line.issuer_cnpj, line)
        name = line.issuer_name or line.description
        return IdentifiedAsset(asset_key.create("FUND", name), AssetType.FUND, name=name)

    def _fund(self, cnpj: Cnpj, line: CdaAsset) -> IdentifiedAsset:
        """CVM tells which funds are ETFs.

        Managers cannot be trusted: they file dozens of Fiagros as "Fundos de Índice".
        """
        fund = self._funds.get(cnpj)
        return IdentifiedAsset(
            asset_key.fund(cnpj),
            AssetType.ETF if fund and fund.is_etf else AssetType.FUND,
            name=fund.name if fund else line.issuer_name or line.description,
        )


def _share_type(security_type: str) -> AssetType | None:
    if security_type.startswith("BDR"):
        return AssetType.BDR
    if security_type.startswith("Ação"):
        return AssetType.STOCK
    return _SHARE_TYPES.get(security_type)


def _government_bond(line: CdaAsset) -> IdentifiedAsset:
    key = (
        asset_key.bond(line.code, line.maturity_date)
        if line.code
        else asset_key.create("BOND", line.description, asset_key.date_text(line.maturity_date))
    )
    return IdentifiedAsset(key, AssetType.GOVERNMENT_BOND, line.code, line.description)


def _debenture(line: CdaAsset) -> IdentifiedAsset:
    if code := line.code or _find_debenture_code(line.description):
        return IdentifiedAsset(asset_key.debenture(code), AssetType.DEBENTURE, code, line.description)
    return _credit("DEBENTURE", AssetType.DEBENTURE, line)


def _option(line: CdaAsset) -> IdentifiedAsset:
    """The code of the exchange already tells a call from a put.

    Without it only the type does, because the text may be just the name of the company.
    """
    if line.code:
        return _derivative("OPTION", AssetType.OPTION, line)
    if option := derivative_code.find_option(line.description):
        code, maturity = option
        key = asset_key.create("OPTION", code, asset_key.date_text(maturity))
        return IdentifiedAsset(key, AssetType.OPTION, code, line.description)
    key = asset_key.create("OPTION", line.security_type, line.description, asset_key.date_text(line.maturity_date))
    return IdentifiedAsset(key, AssetType.OPTION, name=line.description)


def _future(line: CdaAsset) -> IdentifiedAsset:
    if code := derivative_code.find_future(line.code) or derivative_code.find_future(line.description):
        return IdentifiedAsset(asset_key.create("FUTURE", code), AssetType.FUTURE, code, line.description)
    return _derivative("FUTURE", AssetType.FUTURE, line)


def _derivative(prefix: str, asset_type: AssetType, line: CdaAsset) -> IdentifiedAsset:
    key = asset_key.create(prefix, line.code or line.description, asset_key.date_text(line.maturity_date))
    return IdentifiedAsset(key, asset_type, line.code, line.description)


def _foreign(line: CdaAsset, quantity: Decimal | None) -> IdentifiedAsset:
    """The ticker identifies what is traded abroad.

    The rest needs the name too, because the same code, such as "1" or "82", stands for many assets. The date only
    means something in bonds and derivatives: in the others it is made up, and changes from one lot to the next.
    """
    name = _without_quantity(line.issuer_name or line.description, quantity)
    if line.security_type in _FOREIGN_WITH_MATURITY or line.security_type.startswith("Opção"):
        key = asset_key.create("FOREIGN", line.code, name, asset_key.date_text(line.maturity_date))
        return IdentifiedAsset(key, AssetType.FOREIGN, name=name)
    if asset := _find_foreign_ticker(name):
        return asset
    if line.code and (match := _FOREIGN_TICKER.match(line.code)):
        return IdentifiedAsset(asset_key.foreign(match["ticker"]), AssetType.FOREIGN, match["ticker"], name)
    return IdentifiedAsset(asset_key.create("FOREIGN", line.code, name), AssetType.FOREIGN, name=name)


def _credit(prefix: str, asset_type: AssetType, line: CdaAsset) -> IdentifiedAsset:
    """Deposits and credit have no code: issuer, maturity and rate tell one from another."""
    key = asset_key.create(
        prefix,
        line.security_type,
        line.description,
        line.issuer_cnpj or line.issuer_name,
        asset_key.date_text(line.maturity_date),
        line.index_code,
        _number_text(line.index_percentage),
        _number_text(line.spread),
        _number_text(line.fixed_rate),
    )
    return IdentifiedAsset(key, asset_type, name=line.description)


def _number_text(value: Decimal | None) -> str:
    """Up to six decimals, without the zeros at the end."""
    if value is None:
        return ""
    text = f"{round_half_up(value, 6):f}"
    return (text.rstrip("0").rstrip(".") if "." in text else text) or "0"


def _find_ticker(text: str | None) -> str | None:
    match = _TICKER.search(text) if text else None
    return match["ticker"] if match else None


def _find_debenture_code(text: str | None) -> str | None:
    match = _DEBENTURE_CODE.search(text) if text else None
    return match[0] if match else None


def _find_foreign_ticker(name: str | None) -> IdentifiedAsset | None:
    """Some managers write the ticker in the name: "VT US Equity" or "NVDA US - NVIDIA CORP"."""
    match = _FOREIGN_TICKER_IN_NAME.match(name) if name else None
    if match is None:
        return None
    ticker = match["ticker"].upper()
    return IdentifiedAsset(asset_key.foreign(ticker), AssetType.FOREIGN, ticker, match["name"] or None)


def _without_quantity(name: str | None, quantity: Decimal | None) -> str | None:
    """Turns "BROADCOM INC - 67487" into "BROADCOM INC": the quantity changes from fund to fund."""
    match = _TRAILING_NUMBER.search(name) if name else None
    if name is None or match is None:
        return name
    number = Decimal(match["number"].replace(".", "").replace(",", "."))
    return name[: match.start()].rstrip() if abs(number - (quantity or 0)) < 1 else name
