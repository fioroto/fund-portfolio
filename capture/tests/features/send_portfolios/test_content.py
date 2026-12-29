import json
from dataclasses import replace
from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.send_portfolios.content import to_content
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, FinalPortfolio, Holding, HoldingKind, NamedAsset
from tests.support.contract import find_error

SHARE, FUTURE = asset_key.equity("BBAS3"), asset_key.create("FUTURE", "DOLF27")

NAMES = {
    SHARE: NamedAsset(
        SHARE,
        AssetType.STOCK,
        "Banco do Brasil",
        "BBAS3, ação ordinária",
        asset_code="BBAS3",
        isin="BRBBASACNOR3",
        issuer="Banco do Brasil",
        sector="Bancos",
    ),
    FUTURE: NamedAsset(FUTURE, AssetType.FUTURE, "Futuro de dólar", asset_code="DOLF27"),
}

PORTFOLIO = FinalPortfolio(
    cnpj=Cnpj("10406511000161"),
    reference_date=date(2026, 11, 30),
    fund_name="ISHARES IBOVESPA",
    net_asset_value=Decimal("8283122873.20"),
    hidden_percentage=Decimal("12.500000"),
    hidden_until=date(2027, 2, 28),
    holdings=(
        Holding(SHARE, HoldingKind.ASSET, Decimal(100), Decimal("2500.10"), Decimal("87.5")),
        Holding(FUTURE, HoldingKind.DERIVATIVE, None, Decimal("-0.50"), None),
    ),
)


def test_writes_the_portfolio_with_its_assets_in_the_order_of_the_screen() -> None:
    content = to_content(PORTFOLIO, NAMES)

    assert content == {
        "fundName": "ISHARES IBOVESPA",
        "netAssetValue": "8283122873.2",
        "hiddenPercentage": "12.5",
        "hiddenUntil": "2027-02-28",
        "holdings": [
            {
                "holdingKind": "Asset",
                "assetType": "Stock",
                "assetCode": "BBAS3",
                "isin": "BRBBASACNOR3",
                "assetName": "Banco do Brasil",
                "assetDescription": "BBAS3, ação ordinária",
                "issuer": "Banco do Brasil",
                "sector": "Bancos",
                "quantity": "100",
                "marketValue": "2500.1",
                "weight": "87.5",
            },
            {
                "holdingKind": "Derivative",
                "assetType": "Future",
                "assetCode": "DOLF27",
                "assetName": "Futuro de dólar",
                "marketValue": "-0.5",
            },
        ],
        "contentHash": content["contentHash"],
    }
    assert json.loads(json.dumps(content)) == content
    assert find_error("Portfolio", content) is None


def test_leaves_out_what_is_empty() -> None:
    content = to_content(replace(PORTFOLIO, hidden_percentage=Decimal(0), hidden_until=None, holdings=()), NAMES)

    assert content.keys() == {"fundName", "netAssetValue", "hiddenPercentage", "holdings", "contentHash"}
    assert (content["hiddenPercentage"], content["holdings"]) == ("0", [])
    assert find_error("Portfolio", content) is None


def test_cuts_the_texts_that_the_api_would_not_take() -> None:
    long = "n" * 300
    long_names = {
        SHARE: NamedAsset(SHARE, AssetType.STOCK, long, long, long, long, long, long, None, long),
        FUTURE: NAMES[FUTURE],
    }

    content = to_content(replace(PORTFOLIO, fund_name=long), long_names)

    share = content["holdings"][0]
    assert find_error("Portfolio", content) is None
    assert len(content["fundName"]) == 250
    assert {name: len(text) for name, text in share.items() if long.startswith(text)} == {
        "assetName": 250,
        "assetDescription": 250,
        "assetCode": 60,
        "isin": 12,
        "issuer": 150,
        "sector": 100,
        "country": 60,
    }


@pytest.mark.parametrize(
    ("value", "expected"),
    [
        ("10", "10"),
        ("10.00", "10"),
        ("0.000000", "0"),
        ("1E+3", "1000"),
        ("0.00000001", "0.00000001"),
        ("-7.50", "-7.5"),
    ],
)
def test_writes_the_same_number_always_in_the_same_way(value: str, expected: str) -> None:
    content = to_content(replace(PORTFOLIO, net_asset_value=Decimal(value)), NAMES)

    assert content["netAssetValue"] == expected


def test_the_hash_changes_only_with_the_content() -> None:
    def compute_hash(portfolio: FinalPortfolio, names: dict[asset_key.AssetKey, NamedAsset]) -> str:
        return str(to_content(portfolio, names)["contentHash"])

    same_numbers = replace(PORTFOLIO, hidden_percentage=Decimal("12.5"))
    renamed = {**NAMES, SHARE: NAMES[SHARE]._replace(asset_name="BB")}

    before = compute_hash(PORTFOLIO, NAMES)
    assert compute_hash(same_numbers, NAMES) == before
    assert compute_hash(PORTFOLIO, renamed) != before
