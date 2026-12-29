from decimal import Decimal

from fund_capture.shared import asset_key
from fund_capture.shared.model import Holding, HoldingKind, in_screen_order


def test_the_screen_shows_assets_then_liabilities_then_derivatives_the_largest_first() -> None:
    def hold(name: str, kind: HoldingKind, value: int) -> Holding:
        return Holding(asset_key.equity(name), kind, None, Decimal(value), None)

    holdings = [
        hold("DERIVATIVE", HoldingKind.DERIVATIVE, 9000),
        hold("SMALL_DEBT", HoldingKind.LIABILITY, -1),
        hold("SMALL", HoldingKind.ASSET, 1),
        hold("LARGE_DEBT", HoldingKind.LIABILITY, -500),
        hold("TIE_B", HoldingKind.ASSET, 100),
        hold("TIE_A", HoldingKind.ASSET, 100),
        hold("LARGE", HoldingKind.ASSET, 200),
    ]

    assert [holding.asset_key.partition("|")[2] for holding in in_screen_order(holdings)] == (
        ["LARGE", "TIE_A", "TIE_B", "SMALL", "LARGE_DEBT", "SMALL_DEBT", "DERIVATIVE"]
    )
