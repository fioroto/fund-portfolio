"""What one slice hands to the next. These types are everything that a slice knows about the work of another."""

from collections.abc import Iterable, Mapping, Sequence
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from enum import StrEnum
from typing import NamedTuple

from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj


class AssetType(StrEnum):
    """What an asset is, as shown on the screen."""

    STOCK = "Stock"
    UNIT = "Unit"
    BDR = "Bdr"
    SUBSCRIPTION_RIGHT = "SubscriptionRight"
    ETF = "Etf"
    FUND = "Fund"
    FOREIGN = "Foreign"
    GOVERNMENT_BOND = "GovernmentBond"
    REPO = "Repo"
    DEBENTURE = "Debenture"
    BANK_DEPOSIT = "BankDeposit"
    PRIVATE_CREDIT = "PrivateCredit"
    OPTION = "Option"
    FUTURE = "Future"
    SWAP = "Swap"
    FORWARD = "Forward"
    CASH = "Cash"
    RECEIVABLE = "Receivable"
    PAYABLE = "Payable"
    OTHER = "Other"


class HoldingKind(StrEnum):
    """How a holding enters the portfolio."""

    #: Adds to the net asset value.
    ASSET = "Asset"

    #: Subtracts from the net asset value: payables, short positions, written options.
    LIABILITY = "Liability"

    #: A future or swap declared by contract value: listed without weight and out of the sum.
    DERIVATIVE = "Derivative"


_KIND_ORDER = {kind: order for order, kind in enumerate(HoldingKind)}


class Presentation(StrEnum):
    """What explains the fund to the investor."""

    #: The list of assets.
    HOLDINGS = "Holdings"

    #: One asset, such as the foreign ETF that the fund buys to follow its index. The rest is small change.
    SINGLE_ASSET = "SingleAsset"

    #: Futures, for all of the fund or for part of it. They have no weight, and the list shows the money that guarantees
    #: them.
    FUTURES = "Futures"

    #: Nothing: the file does not say which assets these are.
    UNIDENTIFIED = "Unidentified"


class ListedFund(NamedTuple):
    """A fund whose portfolio is wanted."""

    cnpj: Cnpj
    ticker: str | None = None
    name: str | None = None


class Holding(NamedTuple):
    """All the positions of a portfolio in the same asset. The weight goes from 0 to 100."""

    asset_key: AssetKey
    kind: HoldingKind
    quantity: Decimal | None
    market_value: Decimal
    weight: Decimal | None


def in_screen_order(holdings: Iterable[Holding]) -> tuple[Holding, ...]:
    """Assets, liabilities and derivatives, the largest first."""
    return tuple(
        sorted(holdings, key=lambda holding: (_KIND_ORDER[holding.kind], -abs(holding.market_value), holding.asset_key))
    )


@dataclass(frozen=True, slots=True)
class Portfolio:
    """The portfolio of a fund at the end of a month, as its manager declared it and after the checks."""

    cnpj: Cnpj
    reference_date: date
    fund_name: str
    is_etf: bool
    net_asset_value: Decimal

    #: Net share that the manager hides, from 0 to 100.
    hidden_percentage: Decimal

    #: The same without netting assets against liabilities.
    gross_hidden_percentage: Decimal

    #: When everything hidden becomes visible.
    hidden_until: date | None

    #: What is missing for the sum to reach 100.
    undetailed_percentage: Decimal

    #: Why the portfolio cannot be shown, or None.
    rejection_reason: str | None

    #: In the order of the screen. Empty when the portfolio is rejected.
    holdings: tuple[Holding, ...]


class Declaration(NamedTuple):
    """What one or more funds say about an asset. Choosing the name on the screen is up to another slice."""

    asset_key: AssetKey
    asset_type: AssetType
    security_type: str | None = None
    asset_code: str | None = None
    isin: str | None = None
    declared_name: str | None = None
    issuer_cnpj: Cnpj | None = None
    issuer_name: str | None = None
    start_date: date | None = None
    maturity_date: date | None = None
    index_code: str | None = None
    index_percentage: Decimal | None = None
    spread: Decimal | None = None
    fixed_rate: Decimal | None = None
    country: str | None = None


@dataclass(frozen=True, slots=True)
class ImportedMonth:
    """What the file of one month says, after the checks."""

    reference_date: date
    portfolios: Sequence[Portfolio]

    #: Each declaration, and how many funds make it.
    declarations: Sequence[tuple[Declaration, int]]


class Issuer(NamedTuple):
    """The company behind the first four letters of a code."""

    issuer_code: str
    cnpj: Cnpj
    trade_name: str | None
    legal_name: str | None
    sector: str | None

    #: The company told CVM that the code is its own, or the funds name it as the issuer. False when the company was
    #: deduced from the terms of a debenture.
    is_declared: bool


class NamedAsset(NamedTuple):
    """How an asset appears on the screen: the name in the main line and the description in the line below it."""

    asset_key: AssetKey
    asset_type: AssetType
    asset_name: str
    asset_description: str | None = None
    asset_code: str | None = None
    isin: str | None = None

    #: The same text in every asset of the same company, so that the API can add them up.
    issuer: str | None = None
    sector: str | None = None
    maturity_date: date | None = None
    country: str | None = None
    held_fund_cnpj: Cnpj | None = None

    #: False when the file says neither the name of the asset nor who issued it.
    is_identified: bool = True


@dataclass(frozen=True, slots=True)
class ExpandedPortfolio:
    """A portfolio with the funds inside it opened. The percentages go from 0 to 100."""

    cnpj: Cnpj
    reference_date: date

    #: Net share hidden here and in the funds that were opened.
    hidden_percentage: Decimal

    #: When everything hidden becomes visible.
    hidden_until: date | None

    #: What is missing for the sum to reach 100.
    undetailed_percentage: Decimal

    #: What the investor cannot see this month: hidden here or in any fund inside, or in a fund that is late.
    unavailable_percentage: Decimal
    presentation: Presentation

    #: In the order of the screen.
    holdings: tuple[Holding, ...]


class Delivery(NamedTuple):
    """A fund that delivered its portfolio in a month, whether anyone follows it or not."""

    cnpj: Cnpj
    name: str
    net_asset_value: Decimal
    is_etf: bool


#: Who delivered in each month, by its last day.
Deliveries = Mapping[date, Mapping[Cnpj, Delivery]]


class BlockReason(StrEnum):
    """Why the portfolio of a month is not released."""

    #: The manager hides too much, in the fund or in one inside it.
    HIDDEN = "Hidden"

    #: The portfolio fails the checks.
    REJECTED = "Rejected"

    #: The fund, or one inside it, is late.
    NOT_DELIVERED = "NotDelivered"


@dataclass(frozen=True, slots=True)
class ReleasedPortfolio:
    """What the screen may show of a fund in a month. The percentages go from 0 to 100."""

    cnpj: Cnpj
    reference_date: date
    fund_name: str
    net_asset_value: Decimal
    hidden_percentage: Decimal
    hidden_until: date | None
    undetailed_percentage: Decimal
    presentation: Presentation

    #: The last day on the screen.
    display_until: date

    #: In the order of the screen.
    holdings: tuple[Holding, ...]


@dataclass(frozen=True, slots=True)
class BlockedPortfolio:
    """Why there is nothing to show of a fund in a month."""

    cnpj: Cnpj
    reference_date: date
    fund_name: str
    reason: BlockReason
    detail: str | None = None

    #: When what is hidden becomes visible.
    hidden_until: date | None = None


PortfolioRecord = ReleasedPortfolio | BlockedPortfolio
