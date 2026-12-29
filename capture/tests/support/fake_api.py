import json
from typing import Any
from urllib.parse import parse_qs

from tests.support.contract import find_error
from tests.support.local_server import Answer, Request

TOKEN = "a-token"
CLIENT_ID = "fund-capture"
CLIENT_SECRET = "a-secret"


class FakeApi:
    """Keeps what it receives, and refuses what the API would refuse. It also gives the access token."""

    def __init__(self) -> None:
        self.funds: list[dict[str, Any]] = []

        #: The content that is registered, by CNPJ and last day of the month.
        self.portfolios: dict[tuple[str, str], dict[str, Any]] = {}

        #: What was registered or replaced, in order.
        self.received: list[tuple[str, str]] = []

        #: What was removed, in order.
        self.removed: list[tuple[str, str]] = []

        #: Funds whose portfolios it does not let anyone change.
        self.refused_funds: set[str] = set()
        self.is_down = False
        self.token_count = 0

    def answer(self, request: Request) -> Answer:
        if self.is_down:
            return Answer(503, b"Service unavailable")
        if request.path == "/token":
            return self._give_token(request)
        if request.headers.get("Authorization") != f"Bearer {TOKEN}":
            return Answer(401)
        match request.method, request.path.strip("/").split("/"):
            case "GET", ["funds"]:
                return _to_json(self.funds)
            case "GET", ["portfolios"]:
                return _to_json(
                    [
                        {
                            "cnpj": cnpj,
                            "referenceDate": month,
                            "contentHash": content["contentHash"],
                            "updatedAt": "2026-12-25T12:00:00+00:00",
                        }
                        for (cnpj, month), content in self.portfolios.items()
                    ]
                )
            case "PUT", ["funds", cnpj, "portfolios", month]:
                return self._register(cnpj, month, json.loads(request.body))
            case "DELETE", ["funds", cnpj, "portfolios", month]:
                return self._remove(cnpj, month)
        return Answer(404)

    def _give_token(self, request: Request) -> Answer:
        form = {name: values[0] for name, values in parse_qs(request.body.decode()).items()}
        self.token_count += 1
        if (form["grant_type"], form["client_id"], form["client_secret"]) != (
            "client_credentials",
            CLIENT_ID,
            CLIENT_SECRET,
        ):
            return Answer(400, b'{"error": "invalid_client"}')
        return _to_json({"access_token": TOKEN, "expires_in": 3600, "token_type": "Bearer"})

    def _register(self, cnpj: str, month: str, content: dict[str, Any]) -> Answer:
        if cnpj in self.refused_funds:
            return Answer(400, b'{"detail": "FundName is too long."}')
        if error := find_error("Portfolio", content):
            return Answer(400, json.dumps({"detail": error}).encode())
        status = 204 if (cnpj, month) in self.portfolios else 201
        self.portfolios[cnpj, month] = content
        self.received.append((cnpj, month))
        return Answer(status)

    def _remove(self, cnpj: str, month: str) -> Answer:
        if cnpj in self.refused_funds:
            return Answer(403)
        if (cnpj, month) not in self.portfolios:
            return Answer(404)
        del self.portfolios[cnpj, month]
        self.removed.append((cnpj, month))
        return Answer(204)


def _to_json(content: object) -> Answer:
    return Answer(200, json.dumps(content).encode(), {"Content-Type": "application/json"})
