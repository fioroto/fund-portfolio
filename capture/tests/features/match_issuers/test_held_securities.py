from datetime import date

from fund_capture.features.match_issuers.held_securities import (
    HeldDebenture,
    HeldShare,
    find_held_debentures,
    find_held_shares,
)
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, ImportedMonth

OCTOBER, NOVEMBER = date(2026, 10, 31), date(2026, 11, 30)
ISSUED, MATURES = date(2023, 8, 11), date(2033, 8, 11)
BTG_PACTUAL = Cnpj("30306294000145")
AMERICANAS = Cnpj("00776574000156")


def month(day: date, *declarations: tuple[Declaration, int]) -> ImportedMonth:
    return ImportedMonth(day, [], declarations)


def debenture(code: str, issued: date | None, matures: date | None) -> Declaration:
    key = asset_key.debenture(code)
    return Declaration(key, AssetType.DEBENTURE, asset_code=code, start_date=issued, maturity_date=matures)


def share(code: str, issuer: Cnpj | None, asset_type: AssetType = AssetType.STOCK) -> Declaration:
    return Declaration(asset_key.equity(code), asset_type, asset_code=code, issuer_cnpj=issuer)


def test_the_dates_that_most_funds_declare_win_when_both_are_there() -> None:
    wrong = date(2033, 8, 12)

    held = find_held_debentures(
        [
            month(OCTOBER, (debenture("RENTA5", ISSUED, MATURES), 2), (debenture("RENTA5", None, MATURES), 90)),
            month(NOVEMBER, (debenture("RENTA5", ISSUED, wrong), 3), (debenture("RENTA5", ISSUED, MATURES), 2)),
        ]
    )

    assert held == [HeldDebenture("RENTA5", ISSUED, MATURES)]


def test_the_latest_month_decides_a_tie() -> None:
    corrected = date(2034, 8, 11)

    held = find_held_debentures(
        [
            month(NOVEMBER, (debenture("RENTA5", ISSUED, corrected), 1)),
            month(OCTOBER, (debenture("RENTA5", ISSUED, MATURES), 1)),
        ]
    )

    assert held == [HeldDebenture("RENTA5", ISSUED, corrected)]


def test_only_the_code_of_a_debenture_names_one() -> None:
    assert find_held_debentures([month(NOVEMBER, (debenture("RENTA", ISSUED, MATURES), 1))]) == []


def test_counts_the_funds_that_name_the_company_of_each_share() -> None:
    held = find_held_shares(
        [
            month(OCTOBER, (share("BPAC11", BTG_PACTUAL, AssetType.UNIT), 3), (share("AMER3", None), 40)),
            month(NOVEMBER, (share("BPAC3", BTG_PACTUAL), 2), (share("AMER3", AMERICANAS), 1)),
        ]
    )

    assert held == [HeldShare("BPAC", BTG_PACTUAL, 5), HeldShare("AMER", AMERICANAS, 1)]


def test_a_real_subscription_right_does_not_name_the_company() -> None:
    right = share("BPAC1", BTG_PACTUAL, AssetType.SUBSCRIPTION_RIGHT)
    lent = share("BPAC11", BTG_PACTUAL, AssetType.SUBSCRIPTION_RIGHT)

    assert find_held_shares([month(NOVEMBER, (right, 9), (lent, 1))]) == [HeldShare("BPAC", BTG_PACTUAL, 1)]
