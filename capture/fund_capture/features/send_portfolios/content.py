"""What the API receives about the portfolio of a fund in a month."""

import hashlib
import json
from collections.abc import Mapping
from datetime import date
from decimal import Decimal
from typing import Any

from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import FinalPortfolio, Holding, NamedAsset

#: Longer texts are cut to the size of the column where they are kept.
_MAX_LENGTHS = {
    "fundName": 250,
    "assetCode": 60,
    "isin": 12,
    "assetName": 250,
    "assetDescription": 250,
    "issuer": 150,
    "sector": 100,
    "country": 60,
}


def to_content(portfolio: FinalPortfolio, assets: Mapping[AssetKey, NamedAsset]) -> dict[str, Any]:
    """The hash changes only when something else does."""
    content = _write(
        fundName=portfolio.fund_name,
        netAssetValue=portfolio.net_asset_value,
        hiddenPercentage=portfolio.hidden_percentage,
        hiddenUntil=portfolio.hidden_until,
        holdings=[_to_holding(holding, assets[holding.asset_key]) for holding in portfolio.holdings],
    )
    content["contentHash"] = hashlib.sha256(json.dumps(content, sort_keys=True).encode()).hexdigest()
    return content


def _to_holding(holding: Holding, asset: NamedAsset) -> dict[str, Any]:
    return _write(
        holdingKind=holding.kind,
        assetType=asset.asset_type,
        assetCode=asset.asset_code,
        isin=asset.isin,
        assetName=asset.asset_name,
        assetDescription=asset.asset_description,
        issuer=asset.issuer,
        sector=asset.sector,
        maturityDate=asset.maturity_date,
        country=asset.country,
        heldFundCnpj=asset.held_fund_cnpj,
        quantity=holding.quantity,
        marketValue=holding.market_value,
        weight=holding.weight,
    )


def _write(**fields: object) -> dict[str, Any]:
    """Leaves out what is empty. Numbers go as text, because a JSON number loses digits on the way."""
    content: dict[str, Any] = {}
    for name, value in fields.items():
        if value is None:
            continue
        if isinstance(value, Decimal):
            value = _write_number(value)
        elif isinstance(value, date):
            value = value.isoformat()
        elif name in _MAX_LENGTHS and isinstance(value, str):
            value = value[: _MAX_LENGTHS[name]]
        content[name] = value
    return content


def _write_number(value: Decimal) -> str:
    """Without zeros at the end, so that 10 and 10.00 are the same content."""
    text = f"{value:f}"
    return text.rstrip("0").rstrip(".") if "." in text else text
