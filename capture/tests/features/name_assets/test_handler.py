from collections.abc import Sequence
from datetime import date

from fund_capture.features.name_assets.handler import name_assets
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, ImportedMonth, ListedFund, Portfolio
from tests.support.portfolios import holding, portfolio, quota

OCTOBER, NOVEMBER = date(2026, 10, 31), date(2026, 11, 30)
FUND = Cnpj("13143665000104")
ETF = Cnpj("10406511000161")
MCHI = asset_key.foreign("MCHI")


def month(day: date, portfolios: Sequence[Portfolio], *declarations: tuple[Declaration, int]) -> ImportedMonth:
    return ImportedMonth(day, portfolios, declarations)


def test_names_everything_that_some_portfolio_holds_and_nothing_else() -> None:
    share = asset_key.equity("PETR4")
    declared = Declaration(share, AssetType.STOCK, asset_code="PETR4")

    assets = name_assets(
        [
            month(OCTOBER, [portfolio(FUND, holding(share, 1000))], (declared, 1)),
            month(NOVEMBER, [portfolio(FUND, holding(asset_key.REPO, 1000))], (declared._replace(asset_key=MCHI), 1)),
        ],
        [],
        [],
    )

    assert set(assets) == {share, asset_key.REPO, asset_key.NET_CASH}
    assert assets[share].asset_name == "PETR4"


def test_equal_words_add_up_over_the_months_and_the_date_of_each_lot_does_not_count() -> None:
    def say(name: str, maturity: date) -> Declaration:
        return Declaration(
            MCHI, AssetType.FOREIGN, asset_code="MCHI", declared_name=name, maturity_date=maturity, start_date=maturity
        )

    held = [portfolio(FUND, holding(MCHI, 1000))]
    right, wrong = "ISHARES MSCI CHINA ETF", "SOMETHING ELSE ETF"

    assets = name_assets(
        [
            month(OCTOBER, held, (say(right, date(2049, 12, 31)), 2), (say(right, date(2050, 1, 1)), 2)),
            month(NOVEMBER, held, (say(right, date(2050, 1, 2)), 1), (say(wrong, date(2050, 1, 2)), 4)),
        ],
        [],
        [],
    )

    assert assets[MCHI].asset_name == "iShares MSCI China ETF"


def test_the_list_gives_the_name_and_cvm_says_what_the_fund_is() -> None:
    months = [
        month(OCTOBER, [portfolio(ETF, name="OLD NAME FUNDO DE ÍNDICE", is_etf=True)]),
        month(
            NOVEMBER,
            [portfolio(ETF, name="ISHARES IBOVESPA FUNDO DE ÍNDICE", is_etf=True), portfolio(FUND, quota(ETF, 1000))],
        ),
    ]
    key = asset_key.fund(ETF)

    by_cvm = name_assets(months, [], [])[key]
    by_list = name_assets(months, [], [ListedFund(ETF, "BOVA11", "Nome da Lista")])[key]

    assert by_cvm.asset_type is AssetType.ETF
    assert (by_cvm.asset_name, by_cvm.asset_description) == ("iShares Ibovespa", "ETF")
    assert (by_list.asset_name, by_list.asset_description) == ("Nome da Lista", "BOVA11, ETF")
