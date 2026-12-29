"""HTTP requests that are tried again when the server does not answer.

urllib follows the proxy and the certificates configured on the machine.
"""

import json
import time
from collections.abc import Mapping
from dataclasses import dataclass
from functools import cache
from http.client import HTTPException
from typing import Any, NamedTuple
from urllib.error import HTTPError
from urllib.request import HTTPRedirectHandler, OpenerDirector, Request, build_opener

#: Answers of a server that may work in a moment.
_PASSING = frozenset({408, 429, 500, 502, 503, 504})
_MAX_DETAIL_LENGTH = 300


class NoAnswerError(Exception):
    """The server did not answer, or only said that it cannot do it now."""


class RefusedError(Exception):
    """The server answered, and the answer was no."""


class Response(NamedTuple):
    status: int
    body: bytes
    etag: str | None = None

    #: Where a redirect that was not followed leads.
    location: str | None = None

    @property
    def is_success(self) -> bool:
        return self.status // 100 == 2

    def read_json(self) -> Any:
        """None when the body is something else, such as the page of a gateway that answered instead of the server."""
        try:
            return json.loads(self.body)
        except ValueError:
            return None

    def describe(self) -> str:
        """The status and the beginning of what the server says about it, in one line."""
        target = f", to {self.location}" if self.location else ""
        detail = " ".join(self.body.decode("utf-8", "replace").split())[:_MAX_DETAIL_LENGTH]
        return f"status {self.status}{target}. {detail}".rstrip()


@dataclass(frozen=True, slots=True)
class HttpClient:
    #: How long the server may stay silent, in seconds.
    timeout: float = 60

    #: How long to wait before each new attempt, in seconds.
    retry_delays: tuple[float, ...] = (5, 10, 20)

    def send(
        self,
        method: str,
        url: str,
        headers: Mapping[str, str],
        body: bytes | None = None,
        *,
        follow_redirects: bool = False,
    ) -> Response:
        """The answer, whatever it is. Raises NoAnswerError when there is none.

        A redirect is also an answer, because following it would take the headers to another server, with the token.
        """
        request = Request(url, body, dict(headers), method=method)  # noqa: S310 - the settings only accept http and https
        problem = ""
        for delay in (0, *self.retry_delays):
            time.sleep(delay)
            try:
                response = self._send_once(request, _get_opener(follow_redirects))
            except (OSError, HTTPException) as error:
                problem = str(error) or type(error).__name__
                continue
            if response.status not in _PASSING:
                return response
            problem = response.describe()
        raise NoAnswerError(problem)

    def _send_once(self, request: Request, opener: OpenerDirector) -> Response:
        """A transfer cut in the middle raises an error, because the body is shorter than announced."""
        try:
            with opener.open(request, timeout=self.timeout) as response:
                return Response(response.status, response.read(), response.headers.get("ETag"))
        except HTTPError as error:
            with error:
                return Response(error.code, error.read(), location=error.headers.get("Location"))


class _NoRedirects(HTTPRedirectHandler):
    def redirect_request(self, *_: object, **__: object) -> None:
        """Leaves the redirect as the answer."""


@cache
def _get_opener(follow_redirects: bool) -> OpenerDirector:
    """Kept from one request to the next, because it reads all the certificates of the machine."""
    return build_opener() if follow_redirects else build_opener(_NoRedirects)
