import socket
import time
from collections.abc import Callable, Iterator
from contextlib import ExitStack

import pytest

from fund_capture.shared.http_client import HttpClient, NoAnswerError, Response
from tests.support.local_server import Answer, LocalServer, Request

Serve = Callable[[Callable[[Request], Answer]], str]


@pytest.fixture
def serve() -> Iterator[Serve]:
    """Starts a server that answers each request with the function, and gives its address."""
    with ExitStack() as servers:
        yield lambda answer: servers.enter_context(LocalServer(answer)).address


def in_turn(*answers: Answer) -> Callable[[Request], Answer]:
    remaining = iter(answers)
    return lambda _: next(remaining)


def test_sends_the_request_and_gives_back_the_answer(http: HttpClient, serve: Serve) -> None:
    requests: list[Request] = []

    def answer(request: Request) -> Answer:
        requests.append(request)
        return Answer(201, b"done", {"ETag": '"1"'})

    response = http.send("PUT", f"{serve(answer)}/path", {"Authorization": "Bearer x"}, b"content")

    assert response == Response(201, b"done", '"1"')
    ((method, path, headers, body),) = requests
    assert (method, path, headers["Authorization"], body) == ("PUT", "/path", "Bearer x", b"content")


@pytest.mark.parametrize("status", [304, 400, 401, 404])
def test_an_answer_that_will_not_change_is_not_asked_for_again(http: HttpClient, serve: Serve, status: int) -> None:
    response = http.send("GET", serve(in_turn(Answer(status))), {})

    assert (response.status, response.is_success) == (status, False)


def test_a_redirect_is_only_followed_when_asked_to(http: HttpClient, serve: Serve) -> None:
    """The token would go along, to a server that should not have it."""
    visits: list[Request] = []

    def answer(request: Request) -> Answer:
        visits.append(request)
        return Answer(200, b"another server")

    another = serve(answer)
    address = serve(lambda _: Answer(302, b"Moved", {"Location": f"{another}/login"}))

    response = http.send("GET", address, {"Authorization": "Bearer x"})
    assert (response.status, response.describe(), visits) == (302, f"status 302, to {another}/login. Moved", [])

    assert http.send("GET", address, {}, follow_redirects=True).body == b"another server"


@pytest.mark.parametrize("problem", [Answer(503), Answer(429), Answer(200, b"the whole content", is_cut=True)])
def test_tries_again_when_the_server_fails_or_the_transfer_is_cut(
    http: HttpClient, serve: Serve, problem: Answer
) -> None:
    address = serve(in_turn(problem, problem, problem, Answer(200, b"the whole content")))

    assert http.send("GET", address, {}).body == b"the whole content"


def test_gives_up_after_the_last_attempt_and_says_why(http: HttpClient, serve: Serve) -> None:
    address = serve(lambda _: Answer(503, b"<h1>\n  Try later\n</h1>"))

    with pytest.raises(NoAnswerError, match=r"^status 503\. <h1> Try later </h1>$"):
        http.send("GET", address, {})


def test_nobody_is_there(http: HttpClient) -> None:
    with socket.create_server(("127.0.0.1", 0)) as server:
        port = server.getsockname()[1]

    with pytest.raises(NoAnswerError, match="refused"):
        http.send("GET", f"http://127.0.0.1:{port}", {})


def test_does_not_wait_forever_for_a_server_that_says_nothing() -> None:
    with socket.create_server(("127.0.0.1", 0)) as server:
        address = f"http://127.0.0.1:{server.getsockname()[1]}"
        started_at = time.monotonic()

        with pytest.raises(NoAnswerError, match="timed out"):
            HttpClient(timeout=0.05, retry_delays=(0,)).send("GET", address, {})

    assert time.monotonic() - started_at < 5
