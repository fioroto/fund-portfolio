import logging
from collections.abc import Iterable
from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.select_portfolios.handler import SelectionLimits, select_portfolios
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import (
    ExpandedPortfolio,
    FinalPortfolio,
    ImportedMonth,
    ListedFund,
    Portfolio,
    Selection,
)
from tests.support.portfolios import Number, decimal, holding, portfolio

OCTOBER, NOVEMBER, FEBRUARY = date(2026, 10, 31), date(2026, 11, 30), date(2027, 2, 28)
FUND, OTHER_FUND = Cnpj("19909560000191"), Cnpj("10406511000161")
SHARE = holding(asset_key.equity("PETR4"), 900)._replace(weight=Decimal(90))


def expand(
    declared: Portfolio, *, unavailable: Number = 0, late: Number = 0, hidden: Number = 0, until: date | None = None
) -> ExpandedPortfolio:
    return ExpandedPortfolio(
        cnpj=declared.cnpj,
        reference_date=declared.reference_date,
        hidden_percentage=decimal(hidden),
        hidden_until=until if hidden else None,
        unavailable_percentage=decimal(unavailable),
        unavailable_until=until,
        late_percentage=decimal(late),
        holdings=(SHARE,),
    )


def select(
    declared: Iterable[Portfolio],
    expanded: Iterable[ExpandedPortfolio] = (),
    limits: SelectionLimits | None = None,
) -> Selection:
    months = [ImportedMonth(item.reference_date, [item], []) for item in declared]
    return select_portfolios(months, expanded, [ListedFund(FUND)], limits or SelectionLimits())


def test_a_good_portfolio_goes_on_with_what_the_api_keeps() -> None:
    declared = portfolio(FUND, name="ISHARES S&P 500", net_asset_value=5000, is_etf=True)

    selection = select([declared], [expand(declared, unavailable=7, hidden=5, until=FEBRUARY)])

    assert selection == Selection(
        chosen=[
            FinalPortfolio(
                cnpj=FUND,
                reference_date=NOVEMBER,
                fund_name="ISHARES S&P 500",
                net_asset_value=Decimal(5000),
                hidden_percentage=Decimal(5),
                hidden_until=FEBRUARY,
                holdings=(SHARE,),
            )
        ],
        refused=[],
    )


@pytest.mark.parametrize(("unavailable", "is_chosen"), [("20", True), ("20.000001", False), ("100", False)])
def test_up_to_the_limit_it_is_chosen(unavailable: str, is_chosen: bool) -> None:
    declared = portfolio(FUND)

    selection = select([declared], [expand(declared, unavailable=Decimal(unavailable), until=FEBRUARY)])

    assert len(selection.chosen) == is_chosen
    assert selection.refused == ([] if is_chosen else [(FUND, NOVEMBER)])


def test_the_limit_can_be_another() -> None:
    declared = portfolio(FUND)
    expanded = [expand(declared, unavailable=36.59, until=FEBRUARY)]

    assert select([declared], expanded).refused == [(FUND, NOVEMBER)]
    assert select([declared], expanded, SelectionLimits(max_unavailable=Decimal("0.99"))).refused == []


def test_a_rejected_portfolio_is_refused_whatever_the_limit() -> None:
    declared = portfolio(FUND, rejection_reason="The weights add up to 48.42 % of the net asset value.")

    assert select([declared], limits=SelectionLimits(max_unavailable=Decimal(1))) == Selection([], [(FUND, NOVEMBER)])


@pytest.mark.parametrize(
    ("unavailable", "late", "is_refused"), [(99.489798, 99.489798, False), (40, 20, False), (40, 19, True)]
)
def test_a_portfolio_that_only_misses_late_funds_waits_for_them(
    unavailable: float, late: float, is_refused: bool
) -> None:
    declared = portfolio(FUND)

    selection = select([declared], [expand(declared, unavailable=unavailable, late=late)])

    # Waiting is neither one thing nor the other: what the API has from before stays there.
    assert selection == Selection([], [(FUND, NOVEMBER)] if is_refused else [])


def test_only_looks_at_the_funds_of_the_list() -> None:
    declared = [portfolio(FUND), portfolio(OTHER_FUND), portfolio(OTHER_FUND, rejection_reason="It does not add up.")]

    selection = select(declared, map(expand, declared[:2]))

    assert ([item.cnpj for item in selection.chosen], selection.refused) == ([FUND], [])


def test_the_log_says_why_each_portfolio_was_left_out(caplog: pytest.LogCaptureFixture) -> None:
    months = [date(2026, 7, 31), date(2026, 8, 31), date(2026, 9, 30), OCTOBER, NOVEMBER]
    rejected, late, open_ended, hidden, good = (portfolio(FUND, month=month) for month in months)
    rejected = portfolio(FUND, month=months[0], rejection_reason="The net asset value is not positive.")
    expanded = [
        expand(late, unavailable=70, late=65.5),
        expand(open_ended, unavailable=62.5),
        expand(hidden, unavailable=36.5925, until=FEBRUARY),
        expand(good),
    ]

    with caplog.at_level(logging.INFO):
        select([rejected, late, open_ended, hidden, good], expanded)

    assert caplog.messages == [
        "19909560000191 of 2026-07-31 was left out. The net asset value is not positive.",
        "19909560000191 of 2026-08-31 was left out. 65.50 % of it is in funds that are late.",
        "19909560000191 of 2026-09-30 was left out. 62.50 % of it is hidden.",
        "19909560000191 of 2026-10-31 was left out. 36.59 % of it is hidden until 2027-02-28.",
        "1 portfolios are good, 3 are not and 1 wait for late funds.",
    ]
