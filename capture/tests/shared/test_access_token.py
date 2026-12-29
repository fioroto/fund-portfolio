import time

import pytest

from fund_capture.shared.access_token import AccessToken, Credentials
from fund_capture.shared.http_client import HttpClient, RefusedError
from tests.support.fake_api import CLIENT_ID, CLIENT_SECRET, TOKEN, FakeApi
from tests.support.local_server import Answer, LocalServer


def ask(http: HttpClient, api_address: str, secret: str = CLIENT_SECRET) -> AccessToken:
    return AccessToken(http, Credentials(f"{api_address}/token", CLIENT_ID, secret, "api://fund-portfolio/.default"))


def test_asks_for_a_token_only_when_the_one_in_use_is_about_to_end(
    http: HttpClient, api: FakeApi, api_address: str, monkeypatch: pytest.MonkeyPatch
) -> None:
    now = 1000.0
    monkeypatch.setattr(time, "monotonic", lambda: now)
    access = ask(http, api_address)

    assert [access.get(), access.get()] == [TOKEN, TOKEN]
    assert api.token_count == 1

    # It is good for an hour.
    now += 2800
    access.get()
    assert api.token_count == 1
    now += 100
    access.get()
    assert api.token_count == 2


def test_a_page_in_the_place_of_the_token_is_refused(http: HttpClient) -> None:
    with (
        LocalServer(lambda _: Answer(200, b"<h1>Sign in</h1>")) as gateway,
        pytest.raises(RefusedError, match=r"The access to the API was refused: status 200\. <h1>Sign in</h1>"),
    ):
        ask(http, gateway.address).get()


def test_a_wrong_secret_is_refused_and_never_shown(http: HttpClient, api_address: str) -> None:
    access = ask(http, api_address, secret="another-secret")

    with pytest.raises(RefusedError, match=r"The access to the API was refused: status 400.*invalid_client") as error:
        access.get()
    assert "another-secret" not in str(error.value)
    assert "another-secret" not in repr(Credentials("", "", "another-secret"))
