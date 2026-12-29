import logging
from collections.abc import Sequence
from datetime import date
from decimal import Decimal

import pytest

from fund_capture.features.send_portfolios.handler import SendLimits, send_portfolios
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import HttpClient
from fund_capture.shared.model import (
    BlockedPortfolio,
    BlockReason,
    PortfolioRecord,
    Presentation,
    ReleasedPortfolio,
)
from fund_capture.shared.portfolio_api import PortfolioApi
from tests.support.fake_api import TOKEN, FakeApi

SEPTEMBER, OCTOBER, NOVEMBER = date(2026, 9, 30), date(2026, 10, 31), date(2026, 11, 30)
FUNDS = [Cnpj(f"{number:014}") for number in range(1, 101)]
FUND = FUNDS[0]


@pytest.fixture
def client(http: HttpClient, api_address: str) -> PortfolioApi:
    return PortfolioApi(http, api_address, lambda: TOKEN)


def release(cnpj: Cnpj = FUND, month: date = NOVEMBER, net_asset_value: int = 1000) -> ReleasedPortfolio:
    return ReleasedPortfolio(
        cnpj=cnpj,
        reference_date=month,
        fund_name="FUND",
        net_asset_value=Decimal(net_asset_value),
        hidden_percentage=Decimal(0),
        hidden_until=None,
        undetailed_percentage=Decimal(0),
        presentation=Presentation.HOLDINGS,
        display_until=date(2027, 4, 30),
        holdings=(),
    )


def block(reason: BlockReason, cnpj: Cnpj = FUND, month: date = NOVEMBER) -> BlockedPortfolio:
    return BlockedPortfolio(cnpj, month, "FUND", reason)


def send(client: PortfolioApi, *records: PortfolioRecord) -> list[str]:
    return send_portfolios(client, records, {}, SendLimits())


def status(api: FakeApi, cnpj: Cnpj = FUND, month: date = NOVEMBER) -> str:
    content = api.portfolios[cnpj, month.isoformat()]
    return str(content.get("blockReason", "Released"))


def test_sends_once_and_then_only_what_changed(
    api: FakeApi, client: PortfolioApi, caplog: pytest.LogCaptureFixture
) -> None:
    records = [release(cnpj) for cnpj in FUNDS]
    assert send(client, *records) == []
    assert len(api.received) == 100

    api.received.clear()
    with caplog.at_level(logging.INFO):
        assert send(client, *records) == []
    assert api.received == []
    assert "0 portfolios sent, of 100: 100 Released." in caplog.text

    assert send(client, release(net_asset_value=1001), *records[1:]) == []
    assert api.received == [(FUND, "2026-11-30")]


def test_the_newest_month_goes_first(api: FakeApi, client: PortfolioApi) -> None:
    records = [release(cnpj, month) for cnpj in FUNDS for month in (SEPTEMBER, NOVEMBER, OCTOBER)]

    send(client, *records)

    # Eight go at the same time, in batches of 32: the first three batches only have November.
    assert {month for _, month in api.received[:96]} == {"2026-11-30"}
    assert {month for _, month in api.received[-64:]} == {"2026-09-30"}


@pytest.mark.parametrize("reason", [BlockReason.HIDDEN, BlockReason.REJECTED])
def test_a_released_portfolio_may_be_blocked_later(api: FakeApi, client: PortfolioApi, reason: BlockReason) -> None:
    others = [release(cnpj) for cnpj in FUNDS[1:]]
    send(client, release(), *others)

    assert send(client, block(reason), *others) == []

    assert status(api) == reason


@pytest.mark.parametrize("before", [release(), block(BlockReason.HIDDEN), block(BlockReason.REJECTED)])
def test_a_fund_that_disappears_from_the_file_keeps_what_it_delivered(
    api: FakeApi, client: PortfolioApi, before: PortfolioRecord
) -> None:
    send(client, before)
    api.received.clear()

    assert send(client, block(BlockReason.NOT_DELIVERED)) == []

    assert api.received == []


def test_a_late_portfolio_is_replaced_when_it_arrives(api: FakeApi, client: PortfolioApi) -> None:
    send(client, block(BlockReason.NOT_DELIVERED))
    assert status(api) == "NotDelivered"

    send(client, release())

    assert status(api) == "Released"


@pytest.mark.parametrize(("blocked_count", "is_sent"), [(20, True), (21, False)])
def test_nothing_is_sent_when_too_many_portfolios_would_leave_the_screen_at_once(
    api: FakeApi, client: PortfolioApi, blocked_count: int, is_sent: bool
) -> None:
    send(client, *map(release, FUNDS))
    api.received.clear()
    december = release(month=date(2026, 12, 31))

    failures = send(
        client,
        december,
        *(block(BlockReason.REJECTED, cnpj) for cnpj in FUNDS[:blocked_count]),
        *map(release, FUNDS[blocked_count:]),
    )

    assert len(api.received) == (blocked_count + 1 if is_sent else 0)
    assert failures == (
        [] if is_sent else ["21 of the 100 released portfolios would be blocked at once. Nothing was sent."]
    )


def test_portfolios_that_were_never_on_the_screen_do_not_count_for_that_limit(
    api: FakeApi, client: PortfolioApi
) -> None:
    records: Sequence[PortfolioRecord] = [release(), *(block(BlockReason.HIDDEN, cnpj) for cnpj in FUNDS[1:])]

    assert send(client, *records) == []
    assert send(client, *records) == []

    assert len(api.received) == 100


def test_one_refused_portfolio_does_not_stop_the_others(api: FakeApi, client: PortfolioApi) -> None:
    api.refused_funds.add(FUND)

    failures = send(client, *map(release, FUNDS))

    assert failures == [
        f"The portfolio of {FUND} of 2026-11-30 was not registered: The API refused "
        f'PUT /funds/{FUND}/portfolios/2026-11-30: status 400. {{"detail": "FundName is too long."}}'
    ]
    assert len(api.received) == 99


def test_stops_when_the_api_refuses_everything_and_recovers_in_the_next_run(api: FakeApi, client: PortfolioApi) -> None:
    api.refused_funds.update(FUNDS)

    failures = send(client, *map(release, FUNDS))
    assert (len(failures), failures[-1]) == (
        33,
        "The API is not taking any portfolio. The rest was left for the next run.",
    )

    api.refused_funds.clear()
    assert send(client, *map(release, FUNDS)) == []
    assert len(api.received) == 100
