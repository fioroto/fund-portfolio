"""What the API receives about a fund in a month."""

import hashlib
import json
from collections.abc import Mapping
from datetime import date
from decimal import Decimal
from typing import Any

import fund_capture
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cvm_catalog import portfolio_file
from fund_capture.shared.model import BlockedPortfolio, Holding, NamedAsset, PortfolioRecord

#: Longer texts are cut to the size of the column where they are kept.
_MAX_LENGTHS = {
    "fundName": 250,
    "blockDetail": 250,
    "assetCode": 60,
    "isin": 12,
    "assetName": 250,
    "assetDescription": 250,
    "issuer": 150,
    "sector": 100,
    "country": 60,
}


def to_content(record: PortfolioRecord, assets: Mapping[AssetKey, NamedAsset]) -> dict[str, Any]:
    if isinstance(record, BlockedPortfolio):
        return _write(
            fundName=record.fund_name,
            isReleased=False,
            blockReason=record.reason,
            blockDetail=record.detail,
            hiddenUntil=record.hidden_until,
        )
    return _write(
        fundName=record.fund_name,
        isReleased=True,
        netAssetValue=record.net_asset_value,
        hiddenPercentage=record.hidden_percentage,
        hiddenUntil=record.hidden_until,
        undetailedPercentage=record.undetailed_percentage,
        presentation=record.presentation,
        displayUntil=record.display_until,
        holdings=[_to_holding(holding, assets[holding.asset_key]) for holding in record.holdings],
    )


def compute_hash(content: Mapping[str, Any]) -> str:
    """Changes only when something that the API keeps changes."""
    return hashlib.sha256(json.dumps(content, sort_keys=True).encode()).hexdigest()


def add_origin(content: Mapping[str, Any], reference_date: date) -> dict[str, Any]:
    """The content and where it came from. A new version of the program does not send everything again."""
    return {
        **content,
        "sourceFile": portfolio_file(reference_date).name,
        "scriptVersion": fund_capture.__version__,
        "contentHash": compute_hash(content),
    }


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
