from datetime import date

import pytest

from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import HttpClient, RefusedError
from fund_capture.shared.model import ListedFund
from fund_capture.shared.portfolio_api import PortfolioApi, RegisteredPortfolio
from tests.support.fake_api import TOKEN, FakeApi
from tests.support.local_server import Answer, LocalServer

BOVA11 = Cnpj("10406511000161")
NOVEMBER = date(2026, 11, 30)


@pytest.fixture
def client(http: HttpClient, api_address: str) -> PortfolioApi:
    return PortfolioApi(http, f"{api_address}/", lambda: TOKEN)


def test_reads_each_fund_once_and_leaves_out_what_is_not_a_cnpj(api: FakeApi, client: PortfolioApi) -> None:
    api.funds = [
        {"cnpj": "10.406.511/0001-61", "ticker": "BOVA11", "name": None},
        {"cnpj": "TO BE DEFINED", "ticker": "XXXX11"},
        {"cnpj": "10406511000161", "ticker": None, "name": "iShares Ibovespa"},
        {"cnpj": "19909560000191"},
    ]

    assert client.read_funds() == [
        ListedFund(BOVA11, "BOVA11", "iShares Ibovespa"),
        ListedFund(Cnpj("19909560000191"), None, None),
    ]


def test_registers_a_portfolio_and_reads_it_back(api: FakeApi, client: PortfolioApi) -> None:
    content = {
        "fundName": "ISHARES IBOVESPA",
        "isReleased": False,
        "blockReason": "Hidden",
        "sourceFile": "cda_fi_202611.zip",
        "scriptVersion": "1.0.0",
        "contentHash": "0" * 64,
    }

    client.register(BOVA11, NOVEMBER, content)

    assert list(api.portfolios) == [("10406511000161", "2026-11-30")]
    assert client.read_registered() == {(BOVA11, NOVEMBER): RegisteredPortfolio(False, "Hidden", "0" * 64)}


def test_says_what_the_api_refused_and_why(api: FakeApi, client: PortfolioApi) -> None:
    api.refused_funds.add(BOVA11)

    with pytest.raises(
        RefusedError,
        match=r"^The API refused PUT /funds/10406511000161/portfolios/2026-11-30: status 400\. .*FundName is too long",
    ):
        client.register(BOVA11, NOVEMBER, {})


def test_the_page_of_a_gateway_is_not_an_answer_of_the_api(http: HttpClient) -> None:
    """Some firewalls block a request with the status 200. Taken for a success, the portfolio would never get there."""
    with LocalServer(lambda _: Answer(200, b"<h1>Request rejected</h1>")) as gateway:
        client = PortfolioApi(http, gateway.address, lambda: TOKEN)

        with pytest.raises(RefusedError, match=r"GET /funds: status 200\. <h1>Request rejected</h1>"):
            client.read_funds()
        with pytest.raises(RefusedError, match=r"GET /portfolios: status 200\. <h1>Request rejected</h1>"):
            client.read_registered()
        with pytest.raises(RefusedError, match=r"PUT /funds/.*: status 200\. <h1>Request rejected</h1>"):
            client.register(BOVA11, NOVEMBER, {})


def test_a_wrong_token_is_refused(http: HttpClient, api_address: str) -> None:
    with pytest.raises(RefusedError, match="The API refused GET /funds: status 401"):
        PortfolioApi(http, api_address, lambda: "another").read_funds()
