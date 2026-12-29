import logging
from collections.abc import Iterable
from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.send_portfolios.handler import SendLimits, send_portfolios
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import HttpClient
from fund_capture.shared.model import FinalPortfolio, Selection
from fund_capture.shared.portfolio_api import PortfolioApi
from tests.support.fake_api import TOKEN, FakeApi

SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)
FUNDS = [Cnpj(f"{number:014}") for number in range(1, 101)]
FUND = FUNDS[0]


@pytest.fixture
def client(http: HttpClient, api_address: str) -> PortfolioApi:
    return PortfolioApi(http, api_address, lambda: TOKEN)


def choose(cnpj: Cnpj = FUND, month: date = NOVEMBER, net_asset_value: int = 1000) -> FinalPortfolio:
    return FinalPortfolio(cnpj, month, "FUND", Decimal(net_asset_value), Decimal(0), None, holdings=())


def send(
    client: PortfolioApi, *chosen: FinalPortfolio, refused: Iterable[Cnpj] = (), month: date = NOVEMBER
) -> list[str]:
    return send_portfolios(client, Selection(chosen, [(cnpj, month) for cnpj in refused]), {}, SendLimits())


def test_sends_once_and_then_only_what_changed(
    api: FakeApi, client: PortfolioApi, caplog: pytest.LogCaptureFixture
) -> None:
    portfolios = [choose(cnpj) for cnpj in FUNDS]
    assert send(client, *portfolios) == []
    assert len(api.received) == 100

    api.received.clear()
    with caplog.at_level(logging.INFO):
        assert send(client, *portfolios) == []
    assert api.received == []
    assert caplog.messages == ["0 portfolios registered and 0 removed."]

    assert send(client, choose(net_asset_value=1001), *portfolios[1:]) == []
    assert api.received == [(FUND, "2026-11-30")]


def test_the_newest_month_goes_first(api: FakeApi, client: PortfolioApi) -> None:
    send(client, *(choose(cnpj, month) for cnpj in FUNDS for month in (SEPTEMBER, NOVEMBER, OCTOBER)))

    # Eight go at the same time, in batches of 32: the first three batches only have November.
    assert {month for _, month in api.received[:96]} == {"2026-11-30"}
    assert {month for _, month in api.received[-64:]} == {"2026-09-30"}


def test_a_portfolio_that_is_no_longer_good_leaves_the_api(
    api: FakeApi, client: PortfolioApi, caplog: pytest.LogCaptureFixture
) -> None:
    others = [choose(cnpj) for cnpj in FUNDS[1:]]
    send(client, choose(), choose(month=OCTOBER), *others)
    api.received.clear()

    with caplog.at_level(logging.INFO):
        assert send(client, choose(month=OCTOBER), *others, refused=[FUND]) == []

    assert (api.removed, api.received) == ([(FUND, "2026-11-30")], [])
    assert (FUND, "2026-10-31") in api.portfolios
    assert caplog.messages == ["0 portfolios registered and 1 removed."]


def test_what_was_never_registered_is_not_removed(api: FakeApi, client: PortfolioApi) -> None:
    assert send(client, choose(), refused=FUNDS[1:]) == []

    assert (api.received, api.removed) == ([(FUND, "2026-11-30")], [])


def test_what_this_run_says_nothing_about_stays(api: FakeApi, client: PortfolioApi) -> None:
    send(client, *map(choose, FUNDS))

    assert send(client, choose(FUNDS[1])) == []

    assert (len(api.portfolios), api.removed) == (100, [])


@pytest.mark.parametrize(("refused_count", "is_sent"), [(20, True), (21, False)])
def test_nothing_is_sent_when_too_many_portfolios_would_leave_at_once(
    api: FakeApi, client: PortfolioApi, refused_count: int, is_sent: bool
) -> None:
    # The older month, which this run does not look at, does not make the limit looser.
    send(client, *(choose(cnpj, month) for cnpj in FUNDS for month in (SEPTEMBER, NOVEMBER)))
    api.received.clear()
    december = choose(month=date(2026, 12, 31))

    failures = send(client, december, *map(choose, FUNDS[refused_count:]), refused=FUNDS[:refused_count])

    assert (len(api.removed), len(api.received)) == ((refused_count, 1) if is_sent else (0, 0))
    assert failures == (
        [] if is_sent else ["21 of the 100 portfolios in the API would be removed at once. Nothing was sent."]
    )


def test_one_refused_portfolio_does_not_stop_the_others(api: FakeApi, client: PortfolioApi) -> None:
    api.refused_funds.add(FUND)

    failures = send(client, *map(choose, FUNDS))

    assert failures == [
        f"The portfolio of {FUND} of 2026-11-30 was not registered: The API refused "
        f'PUT /funds/{FUND}/portfolios/2026-11-30: status 400. {{"detail": "FundName is too long."}}'
    ]
    assert len(api.received) == 99


def test_a_refused_removal_does_not_stop_the_others(api: FakeApi, client: PortfolioApi) -> None:
    send(client, *map(choose, FUNDS))
    api.refused_funds.add(FUND)

    (failure,) = send(client, *map(choose, FUNDS[2:]), refused=FUNDS[:2])

    assert failure.startswith(f"The portfolio of {FUND} of 2026-11-30 was not removed: The API refused DELETE ")
    assert api.removed == [(FUNDS[1], "2026-11-30")]


def test_stops_when_the_api_refuses_everything_and_recovers_in_the_next_run(api: FakeApi, client: PortfolioApi) -> None:
    api.refused_funds.update(FUNDS)

    failures = send(client, *map(choose, FUNDS))
    assert (len(failures), failures[-1]) == (
        33,
        "The API is refusing everything. The rest was left for the next run.",
    )

    api.refused_funds.clear()
    assert send(client, *map(choose, FUNDS)) == []
    assert len(api.received) == 100
