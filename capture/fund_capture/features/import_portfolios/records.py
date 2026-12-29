"""What is read from the monthly file, before the checks."""

from dataclasses import dataclass, field
from datetime import date
from decimal import Decimal
from typing import NamedTuple

from fund_capture.features.import_portfolios.application import Application
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Delivery


class CdaAsset(NamedTuple):
    """The part of a line that describes the asset. The same description comes in the lines of many funds."""

    application: Application

    #: TP_ATIVO, such as "Ação ordinária". Empty in some lines of ETFs.
    security_type: str = ""
    code: str | None = None
    description: str | None = None
    isin: str | None = None

    #: Who issued the asset, or which fund the quota belongs to.
    issuer_cnpj: Cnpj | None = None
    issuer_name: str | None = None
    start_date: date | None = None
    maturity_date: date | None = None
    index_code: str | None = None
    index_percentage: Decimal | None = None
    spread: Decimal | None = None
    fixed_rate: Decimal | None = None
    country: str | None = None


class CdaLine(NamedTuple):
    """One line of any of the position files, all brought to the same format."""

    fund: Cnpj
    asset: CdaAsset
    quantity: Decimal | None
    market_value: Decimal


class HiddenLine(NamedTuple):
    """Value that the manager hides, by group of positions, and the day on which CVM shows it."""

    fund: Cnpj
    application: Application
    market_value: Decimal
    hidden_until: date | None


class IdentifiedAsset(NamedTuple):
    """What a line is about."""

    #: The same in every fund and month, with a mark when the position is short.
    key: AssetKey

    #: What the line says that the asset is.
    type: AssetType

    #: The code by which people know the asset, wherever the line had it.
    code: str | None = None

    #: The name as declared, without the codes and quantities that some managers add.
    name: str | None = None


class Position(NamedTuple):
    """A line after the reading rules: which asset it is, and its value with the sign that enters the sum."""

    asset: IdentifiedAsset
    application: Application

    #: Market value, negative when it subtracts from the portfolio.
    value: Decimal

    #: None when it is not informed or makes no sense, as in cash.
    quantity: Decimal | None

    #: The company behind a share, when the price can tell which one it is. A warrant that costs almost nothing to
    #: exercise has the price of the share, so it has no issuer here.
    issuer: Cnpj | None = None


@dataclass(slots=True)
class DeclaredPortfolio:
    """Everything that the manager of one fund declared in the month."""

    fund: Delivery
    reference_date: date
    positions: list[Position] = field(default_factory=list)
    hidden_lines: list[HiddenLine] = field(default_factory=list)
