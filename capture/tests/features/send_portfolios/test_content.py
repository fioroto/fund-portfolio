import json
from dataclasses import replace
from datetime import date
from decimal import Decimal

import pytest

import fund_capture
from fund_capture.features.send_portfolios.content import add_origin, compute_hash, to_content
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    AssetType,
    BlockedPortfolio,
    BlockReason,
    Holding,
    HoldingKind,
    NamedAsset,
    Presentation,
    ReleasedPortfolio,
)
from tests.support.contract import find_error

NOVEMBER = date(2026, 11, 30)
ETF = Cnpj("10406511000161")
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

RELEASED = ReleasedPortfolio(
    cnpj=ETF,
    reference_date=NOVEMBER,
    fund_name="ISHARES IBOVESPA",
    net_asset_value=Decimal("8283122873.20"),
    hidden_percentage=Decimal(0),
    hidden_until=None,
    undetailed_percentage=Decimal("0.500000"),
    presentation=Presentation.HOLDINGS,
    display_until=date(2027, 4, 30),
    holdings=(
        Holding(SHARE, HoldingKind.ASSET, Decimal(100), Decimal("2500.10"), Decimal("99.5")),
        Holding(FUTURE, HoldingKind.DERIVATIVE, None, Decimal("-0.50"), None),
    ),
)


def test_writes_a_released_portfolio_with_its_assets_in_the_order_of_the_screen() -> None:
    assert to_content(RELEASED, NAMES) == {
        "fundName": "ISHARES IBOVESPA",
        "isReleased": True,
        "netAssetValue": "8283122873.2",
        "hiddenPercentage": "0",
        "undetailedPercentage": "0.5",
        "presentation": "Holdings",
        "displayUntil": "2027-04-30",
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
                "weight": "99.5",
            },
            {
                "holdingKind": "Derivative",
                "assetType": "Future",
                "assetCode": "DOLF27",
                "assetName": "Futuro de dólar",
                "marketValue": "-0.5",
            },
        ],
    }


def test_writes_a_blocked_portfolio_with_the_reason_and_no_figures() -> None:
    blocked = BlockedPortfolio(
        ETF, NOVEMBER, "ISHARES IBOVESPA", BlockReason.HIDDEN, "62.50 % is hidden.", date(2027, 2, 28)
    )

    assert to_content(blocked, {}) == {
        "fundName": "ISHARES IBOVESPA",
        "isReleased": False,
        "blockReason": "Hidden",
        "blockDetail": "62.50 % is hidden.",
        "hiddenUntil": "2027-02-28",
    }


def test_the_text_is_ready_for_json() -> None:
    content = add_origin(to_content(RELEASED, NAMES), NOVEMBER)

    assert json.loads(json.dumps(content)) == content


def test_cuts_the_texts_that_the_api_would_not_take() -> None:
    long = "n" * 300
    long_names = {
        SHARE: NamedAsset(SHARE, AssetType.STOCK, long, long, long, long, long, long, None, long),
        FUTURE: NAMES[FUTURE],
    }

    content = to_content(replace(RELEASED, fund_name=long), long_names)

    share = content["holdings"][0]
    assert find_error("Portfolio", add_origin(content, NOVEMBER)) is None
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
    content = to_content(replace(RELEASED, net_asset_value=Decimal(value)), NAMES)

    assert content["netAssetValue"] == expected


def test_only_what_the_api_keeps_changes_the_hash(monkeypatch: pytest.MonkeyPatch) -> None:
    content = to_content(RELEASED, NAMES)
    same_numbers = replace(RELEASED, undetailed_percentage=Decimal("0.5"))
    renamed = {**NAMES, SHARE: NAMES[SHARE]._replace(asset_name="BB")}

    assert compute_hash(to_content(same_numbers, NAMES)) == compute_hash(content)
    assert compute_hash(to_content(RELEASED, renamed)) != compute_hash(content)

    before = add_origin(content, NOVEMBER)
    monkeypatch.setattr(fund_capture, "__version__", "99.0.0")
    after = add_origin(content, NOVEMBER)
    assert (before["sourceFile"], after["scriptVersion"]) == ("cda_fi_202611.zip", "99.0.0")
    assert before["contentHash"] == after["contentHash"] == compute_hash(content)
