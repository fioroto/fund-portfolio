"""Lines of the monthly file, with only what each test cares about."""

from decimal import Decimal
from typing import Any

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.asset_classifier import AssetClassifier
from fund_capture.features.import_portfolios.records import CdaAsset, CdaLine, Position
from fund_capture.shared.cnpj import Cnpj

HOLDER = Cnpj("20485420000112")


def line(
    application: Application,
    *,
    fund: Cnpj = HOLDER,
    quantity: Decimal | float | None = 1000,
    market_value: Decimal | float = 1000,
    **asset: Any,
) -> CdaLine:
    return CdaLine(
        fund,
        CdaAsset(application, **asset),
        None if quantity is None else Decimal(str(quantity)),
        Decimal(str(market_value)),
    )


def classify(declared: CdaLine) -> Position:
    """What the line becomes when no other fund says anything."""
    return AssetClassifier({}, set()).classify(declared)
