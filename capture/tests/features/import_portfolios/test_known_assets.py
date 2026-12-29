from decimal import Decimal

import pytest

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.known_assets import KnownAssets
from fund_capture.features.import_portfolios.records import IdentifiedAsset, Position
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, ListedFund

BOVA11 = asset_key.fund(Cnpj("10406511000161"))
EXCHANGE = asset_key.fund(Cnpj("02584094000119"))


@pytest.fixture
def known_assets() -> KnownAssets:
    known_assets = KnownAssets([])
    for asset in (
        IdentifiedAsset(asset_key.equity("BPAC11"), AssetType.UNIT, "BPAC11", "BTGP BANCO UNT N2"),
        IdentifiedAsset(asset_key.debenture("AEGPB7"), AssetType.DEBENTURE, "AEGPB7", "DEB"),
        IdentifiedAsset(asset_key.equity("BOVA11"), AssetType.ETF, "BOVA11"),
        IdentifiedAsset(asset_key.to_short(BOVA11), AssetType.ETF, "BOVA11", "ISHARES IBOVESPA"),
        IdentifiedAsset(asset_key.foreign("VALE"), AssetType.FOREIGN, "VALE"),
    ):
        known_assets.observe(asset)
    return known_assets


def other(text: str) -> Position:
    asset = IdentifiedAsset(asset_key.create("OTHER", text), AssetType.OTHER, name=text)
    return Position(asset, Application.OTHER, Decimal(100), Decimal(2))


def liability(text: str | None) -> Position:
    asset = IdentifiedAsset(asset_key.OTHER_LIABILITY, AssetType.PAYABLE, name=text)
    return Position(asset, Application.OTHER_LIABILITY, Decimal(-100), None)


def share(asset: IdentifiedAsset) -> Position:
    return Position(asset, Application.SHARE, Decimal(100), Decimal(2))


@pytest.mark.parametrize(
    ("text", "expected_key", "expected_application"),
    [
        ("BPAC11", "EQUITY|BPAC11", Application.SHARE),
        ("BPAC11 - BANCO BTG PACTUAL SA - BPAC11", "EQUITY|BPAC11", Application.SHARE),
        (
            "AEGPB7 - AEGEA SANEAMENTO E PARTICIPACOES S.A. - AEGPB7",
            "DEBENTURE|AEGPB7",
            Application.DEBENTURE,
        ),
        ("DEB INCENT TRIBUTADA - AEGEA SANEAMENTO - aegpb7", "DEBENTURE|AEGPB7", Application.DEBENTURE),
    ],
)
def test_an_asset_filed_as_other_is_the_one_that_its_text_names(
    known_assets: KnownAssets, text: str, expected_key: str, expected_application: Application
) -> None:
    position = known_assets.identify(other(text))

    assert (position.asset.key, position.application) == (expected_key, expected_application)
    assert (position.value, position.quantity) == (100, 2)


@pytest.mark.parametrize(
    "text",
    [
        "TFLE19",
        "VALE",
        "VALORES A PAGAR - POSIÇÃO VENDIDA DE BPAC11",
        "SWAP - BPAC11 X CDIE - 15/03/2027",
        "CRIPTOATIVOS",
    ],
)
def test_anything_else_stays_as_declared(known_assets: KnownAssets, text: str) -> None:
    position = other(text)

    assert known_assets.identify(position) is position


def test_a_share_among_the_liabilities_is_a_short_position(known_assets: KnownAssets) -> None:
    position = known_assets.identify(liability("BOVA11 - ISHARES BOVA CI - BOVA11"))

    assert (position.asset.key, position.application) == (asset_key.to_short(BOVA11), Application.BORROWED_SHARE)
    assert position.value == -100
    assert known_assets.identify(liability("AEGPB7")).asset.key == asset_key.OTHER_LIABILITY
    assert known_assets.identify(liability(None)).asset.key == asset_key.OTHER_LIABILITY


@pytest.mark.parametrize(
    ("declared", "expected"),
    [
        ("EQUITY|BOVA11", "FUND|10406511000161"),
        ("SHORT|EQUITY|BOVA11", "SHORT|FUND|10406511000161"),
        ("FUND|02584094000119", "FUND|10406511000161"),
        ("FUND|10406511000161", "FUND|10406511000161"),
    ],
)
def test_a_quota_belongs_to_the_fund_that_most_lines_name(
    known_assets: KnownAssets, declared: str, expected: str
) -> None:
    # Some managers write no CNPJ next to the code, and some write the one of the exchange.
    known_assets.observe(IdentifiedAsset(BOVA11, AssetType.ETF, "BOVA11"))
    known_assets.observe(IdentifiedAsset(EXCHANGE, AssetType.FUND, "BOVA11"))
    position = share(IdentifiedAsset(AssetKey(declared), AssetType.ETF, "BOVA11"))

    assert known_assets.identify(position).asset.key == expected


def test_a_code_too_short_to_name_an_issuer_does_not_stop_the_month(known_assets: KnownAssets) -> None:
    debenture = IdentifiedAsset(asset_key.debenture("DEB"), AssetType.DEBENTURE, "DEB")

    known_assets.observe(debenture)

    assert known_assets.identify_asset(debenture) == debenture


def test_the_cnpj_of_the_exchange_comes_with_the_codes_of_many_funds(known_assets: KnownAssets) -> None:
    shopping_fund = asset_key.fund(Cnpj("17554274000125"))
    known_assets.observe(IdentifiedAsset(EXCHANGE, AssetType.FUND, "VISC11"))
    known_assets.observe(IdentifiedAsset(EXCHANGE, AssetType.FUND, "VGHF11"))
    known_assets.observe(IdentifiedAsset(shopping_fund, AssetType.FUND, "VISC11"))

    # Nobody wrote the right CNPJ next to VGHF11, so only the code is certain.
    assert known_assets.identify_asset(IdentifiedAsset(EXCHANGE, AssetType.FUND, "VISC11")).key == shopping_fund
    assert known_assets.identify_asset(IdentifiedAsset(EXCHANGE, AssetType.FUND, "VGHF11")).key == asset_key.equity(
        "VGHF11"
    )


def test_one_line_with_the_wrong_cnpj_does_not_take_it_from_its_fund(known_assets: KnownAssets) -> None:
    logistics_fund = IdentifiedAsset(asset_key.fund(Cnpj("11728688000147")), AssetType.FUND, "HGLG11")
    for code in ("HGLG11", "HGLG12", "BTLG11"):
        known_assets.observe(logistics_fund._replace(code=code))

    assert known_assets.identify_asset(logistics_fund) == logistics_fund
    assert known_assets.identify_asset(logistics_fund._replace(code="BTLG11")).key == asset_key.equity("BTLG11")


def test_the_code_in_the_list_of_funds_wins_over_every_line() -> None:
    known_assets = KnownAssets([ListedFund(Cnpj("10406511000161"), "BOVA11"), ListedFund(Cnpj("19909560000191"))])
    declared = IdentifiedAsset(asset_key.equity("BOVA11"), AssetType.ETF, "BOVA11")
    known_assets.observe(declared)

    assert known_assets.identify(share(declared)).asset.key == BOVA11


def test_a_unit_that_one_line_takes_for_a_quota_is_still_a_unit(known_assets: KnownAssets) -> None:
    wrong = IdentifiedAsset(BOVA11, AssetType.FUND, "BPAC11")
    known_assets.observe(IdentifiedAsset(asset_key.equity("BPAC11"), AssetType.UNIT, "BPAC11"))
    known_assets.observe(wrong)

    assert known_assets.identify(share(wrong)).asset.key == asset_key.equity("BPAC11")


def test_a_line_with_a_proper_type_does_not_change(known_assets: KnownAssets) -> None:
    asset = IdentifiedAsset(asset_key.PAYABLE, AssetType.PAYABLE, name="BPAC11")
    payable = Position(asset, Application.PAYABLE, Decimal(-100), None)

    assert known_assets.identify(payable) == payable
