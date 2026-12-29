from datetime import date

import pytest

from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj

BOVA11 = Cnpj("10406511000161")


def test_reads_like_what_it_identifies() -> None:
    assert asset_key.equity("PETR4") == "EQUITY|PETR4"
    assert asset_key.bond("210100", date(2028, 9, 1)) == "BOND|210100|2028-09-01"
    assert asset_key.debenture("RENTA5") == "DEBENTURE|RENTA5"
    assert asset_key.fund(BOVA11) == "FUND|10406511000161"


def test_ignores_case_accents_and_repeated_spaces() -> None:
    assert asset_key.create("OTHER", "Precatório  Federal ") == asset_key.create("OTHER", "PRECATORIO FEDERAL")


def test_skips_empty_parts() -> None:
    assert asset_key.create("OTHER", "A", None, " ", "B") == "OTHER|A|B"


def test_a_text_cannot_add_a_part() -> None:
    assert asset_key.create("OTHER", "A|B") == "OTHER|A?B"


def test_shortens_a_long_text_without_mixing_two_assets() -> None:
    common = "X" * asset_key.MAX_LENGTH
    first, second = asset_key.create("OTHER", common + "1"), asset_key.create("OTHER", common + "2")

    assert first != second
    assert max(len(first), len(second)) <= asset_key.MAX_LENGTH


def test_leaves_room_for_the_mark_of_a_short_position() -> None:
    for length in range(asset_key.MAX_LENGTH - 20, asset_key.MAX_LENGTH + 20):
        assert len(asset_key.to_short(asset_key.create("OPTION", "X" * length))) <= asset_key.MAX_LENGTH


def test_a_short_position_is_another_asset_that_leads_back_to_the_first() -> None:
    asset = asset_key.equity("VALE3")

    assert not asset_key.is_short(asset)
    assert asset_key.is_short(asset_key.to_short(asset))
    assert asset_key.underlying(asset_key.to_short(asset)) == asset


def test_tells_which_fund_is_held() -> None:
    assert asset_key.held_fund(asset_key.fund(BOVA11)) == BOVA11
    assert asset_key.held_fund(asset_key.equity("BOVA11")) is None


@pytest.mark.parametrize(
    ("key", "expected"),
    [
        (asset_key.bond("210100", date(2028, 9, 1)), date(2028, 9, 1)),
        (asset_key.bond("210100", None), None),
        (asset_key.create("OTHER", "2028-13-01"), None),
        (asset_key.REPO, None),
    ],
)
def test_tells_the_maturity_when_there_is_one(key: asset_key.AssetKey, expected: date | None) -> None:
    assert asset_key.maturity_date(key) == expected
