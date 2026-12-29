"""Access to the API: the client credentials flow of OAuth 2, for a program and not for a person."""

import math
import time
from dataclasses import dataclass, field
from threading import Lock
from urllib.parse import urlencode

from fund_capture.shared.http_client import HttpClient, RefusedError

_USABLE_SHARE = 0.8


@dataclass(frozen=True, slots=True)
class Credentials:
    token_address: str
    client_id: str
    client_secret: str = field(repr=False)
    scope: str = ""


class AccessToken:
    """Asks for a new token before the one in use ends."""

    def __init__(self, http: HttpClient, credentials: Credentials) -> None:
        self._http = http
        self._credentials = credentials
        self._lock = Lock()
        self._value = ""
        self._renew_at = -math.inf

    def get(self) -> str:
        with self._lock:
            if time.monotonic() > self._renew_at:
                self._renew()
            return self._value

    def _renew(self) -> None:
        form = {
            "grant_type": "client_credentials",
            "client_id": self._credentials.client_id,
            "client_secret": self._credentials.client_secret,
        }
        if self._credentials.scope:
            form["scope"] = self._credentials.scope
        asked_at = time.monotonic()
        response = self._http.send(
            "POST",
            self._credentials.token_address,
            {"Content-Type": "application/x-www-form-urlencoded"},
            urlencode(form).encode(),
        )
        answer = response.read_json()
        if not response.is_success or answer is None:
            raise RefusedError(f"The access to the API was refused: {response.describe()}")
        self._value = answer["access_token"]
        self._renew_at = asked_at + float(answer["expires_in"]) * _USABLE_SHARE
