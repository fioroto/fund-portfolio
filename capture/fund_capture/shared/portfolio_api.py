"""The API that keeps the portfolios. It stores what it receives and gives back what it has."""

import json
from collections.abc import Callable, Mapping
from datetime import date
from typing import Any

from fund_capture.shared.cnpj import Cnpj, parse_cnpj
from fund_capture.shared.http_client import HttpClient, RefusedError, Response
from fund_capture.shared.model import ListedFund

#: The hash of the content of each portfolio that the API has, by fund and month.
Registered = Mapping[tuple[Cnpj, date], str]


class PortfolioApi:
    def __init__(self, http: HttpClient, base_address: str, get_token: Callable[[], str]) -> None:
        self._http = http
        self._base_address = base_address.rstrip("/")
        self._get_token = get_token

    def read_funds(self) -> list[ListedFund]:
        """The funds whose portfolios are captured, once each, even if one has two tickers."""
        funds: dict[Cnpj, ListedFund] = {}
        for item in self._read("/funds"):
            if cnpj := parse_cnpj(item["cnpj"]):
                known = funds.get(cnpj, ListedFund(cnpj, None, None))
                funds[cnpj] = ListedFund(
                    cnpj,
                    max(filter(None, (known.ticker, item.get("ticker"))), default=None),
                    max(filter(None, (known.name, item.get("name"))), default=None),
                )
        return list(funds.values())

    def read_registered(self) -> Registered:
        return {
            (Cnpj(item["cnpj"]), date.fromisoformat(item["referenceDate"])): item["contentHash"]
            for item in self._read("/portfolios")
        }

    def register(self, cnpj: Cnpj, reference_date: date, content: Mapping[str, Any]) -> None:
        """Creates the portfolio of a fund in a month, or replaces it. Sending it again changes nothing."""
        path = _path(cnpj, reference_date)
        response = self._send("PUT", path, json.dumps(content).encode())
        # Nothing else will do: the page of a firewall that blocked the request also comes with the status 200.
        if response.status not in (201, 204):
            raise _refuse("PUT", path, response)

    def remove(self, cnpj: Cnpj, reference_date: date) -> None:
        """Removing it again changes nothing."""
        path = _path(cnpj, reference_date)
        response = self._send("DELETE", path)
        if response.status not in (204, 404):
            raise _refuse("DELETE", path, response)

    def _read(self, path: str) -> list[dict[str, Any]]:
        response = self._send("GET", path)
        items: list[dict[str, Any]] | None = response.read_json()
        if response.status != 200 or items is None:
            raise _refuse("GET", path, response)
        return items

    def _send(self, method: str, path: str, body: bytes | None = None) -> Response:
        headers = {"Authorization": f"Bearer {self._get_token()}", "Content-Type": "application/json"}
        return self._http.send(method, self._base_address + path, headers, body)


def _path(cnpj: Cnpj, reference_date: date) -> str:
    return f"/funds/{cnpj}/portfolios/{reference_date}"


def _refuse(method: str, path: str, response: Response) -> RefusedError:
    return RefusedError(f"The API refused {method} {path}: {response.describe()}")
