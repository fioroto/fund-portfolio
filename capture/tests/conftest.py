from collections.abc import Iterator

import pytest

from fund_capture.shared.http_client import HttpClient
from tests.support.fake_api import FakeApi
from tests.support.fake_cvm import FakeCvm
from tests.support.local_server import LocalServer


@pytest.fixture(autouse=True)
def _no_proxy_for_this_machine(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("no_proxy", "127.0.0.1")
    monkeypatch.setenv("NO_PROXY", "127.0.0.1")


@pytest.fixture
def http() -> HttpClient:
    """Tries as many times as the real one, without waiting."""
    return HttpClient(timeout=5, retry_delays=(0, 0, 0))


@pytest.fixture
def cvm() -> FakeCvm:
    return FakeCvm()


@pytest.fixture
def cvm_address(cvm: FakeCvm) -> Iterator[str]:
    with LocalServer(cvm.answer) as server:
        yield f"{server.address}/dados/"


@pytest.fixture
def api() -> FakeApi:
    return FakeApi()


@pytest.fixture
def api_address(api: FakeApi) -> Iterator[str]:
    with LocalServer(api.answer) as server:
        yield server.address
