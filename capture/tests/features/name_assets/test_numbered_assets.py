"""An administrator gives a number to each asset abroad, and some months the number is all that the fund writes."""

from datetime import date

from fund_capture.features.name_assets.numbered_assets import find_tickers
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, ImportedMonth
from tests.support.portfolios import holding, portfolio

SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)
FUND, OTHER_FUND = Cnpj("19909560000191"), Cnpj("20485420000112")

IVV, QQQ = asset_key.foreign("IVV"), asset_key.foreign("QQQ")
NUMBERED = asset_key.create("FOREIGN", "9000032", "VANECK AGRIBUSINESS")


def beside(ticker: str, number: str) -> Declaration:
    """The number in the place of the name of a ticker."""
    return Declaration(asset_key.foreign(ticker), AssetType.FOREIGN, asset_code=ticker, declared_name=number)


def month(day: date, held: dict[Cnpj, AssetKey], *declarations: Declaration) -> ImportedMonth:
    portfolios = [portfolio(fund, holding(key, 1000), month=day) for fund, key in held.items()]
    return ImportedMonth(day, portfolios, [(declared, 1) for declared in declarations])


def test_a_number_is_the_ticker_that_the_same_fund_held_before() -> None:
    october = month(OCTOBER, {FUND: IVV}, beside("IVV", "9000032"))
    november = month(NOVEMBER, {FUND: NUMBERED})

    assert find_tickers([november, october]) == {NUMBERED: IVV}


def test_the_number_of_another_fund_says_nothing() -> None:
    october = month(OCTOBER, {OTHER_FUND: IVV}, beside("IVV", "9000032"))

    assert find_tickers([october, month(NOVEMBER, {FUND: NUMBERED})]) == {}


def test_the_ticker_has_to_come_before_the_number_alone() -> None:
    october = month(OCTOBER, {FUND: NUMBERED})
    november = month(NOVEMBER, {FUND: IVV}, beside("IVV", "9000032"))

    assert find_tickers([october, november]) == {}


def test_the_latest_ticker_beside_the_number_counts() -> None:
    september = month(SEPTEMBER, {FUND: QQQ}, beside("QQQ", "9000032"))
    october = month(OCTOBER, {FUND: IVV}, beside("IVV", "9000032"))

    assert find_tickers([september, october, month(NOVEMBER, {FUND: NUMBERED})]) == {NUMBERED: IVV}


def test_when_the_funds_disagree_nobody_knows() -> None:
    october = month(OCTOBER, {FUND: IVV, OTHER_FUND: QQQ}, beside("IVV", "9000032"), beside("QQQ", "9000032"))
    november = month(NOVEMBER, {FUND: NUMBERED, OTHER_FUND: NUMBERED})

    assert find_tickers([october, november]) == {}


def test_a_short_number_stands_for_many_assets() -> None:
    short = asset_key.create("FOREIGN", "82", "VANECK AGRIBUSINESS")

    assert find_tickers([month(OCTOBER, {FUND: IVV}, beside("IVV", "82")), month(NOVEMBER, {FUND: short})]) == {}
