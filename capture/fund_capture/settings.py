"""What changes from one installation to another: a TOML file, and the secrets from the environment.

Everything is checked before the program starts. A name that it does not know is an error, because a limit written with
a wrong letter would be ignored in silence.
"""

import tomllib
from collections.abc import Mapping
from dataclasses import dataclass, field, fields
from decimal import Decimal
from pathlib import Path
from typing import Any, TypeVar

from fund_capture.features.expand_portfolios.look_through import ExpansionLimits
from fund_capture.features.expand_portfolios.presentation_selector import PresentationLimits
from fund_capture.features.import_portfolios.portfolio_checker import Limits
from fund_capture.features.release_portfolios.handler import ReleaseLimits
from fund_capture.features.send_portfolios.handler import SendLimits
from fund_capture.shared.access_token import Credentials

_L = TypeVar("_L", Limits, ExpansionLimits, PresentationLimits, ReleaseLimits, SendLimits)


class SettingsError(Exception):
    """The settings do not allow the program to run."""


@dataclass(frozen=True, slots=True)
class Settings:
    api_address: str

    #: A token that is ready, or how to ask for one.
    access: str | Credentials = field(repr=False)
    cvm_address: str
    folder: Path
    processes: int
    import_limits: Limits
    expansion_limits: ExpansionLimits
    release_limits: ReleaseLimits
    send_limits: SendLimits


def load_settings(path: Path, environment: Mapping[str, str]) -> Settings:
    try:
        with path.open("rb") as file:
            content = tomllib.load(file, parse_float=Decimal)
    except FileNotFoundError:
        raise SettingsError(f"{path} does not exist. Copy settings.example.toml and fill it in.") from None
    except (tomllib.TOMLDecodeError, UnicodeDecodeError) as error:
        raise SettingsError(f"{path} is not a TOML file: {error}") from error

    api, cvm, capture, limits = (_Table(name, content.pop(name, {})) for name in ("api", "cvm", "capture", "limits"))
    if content:
        raise SettingsError(f"{', '.join(content)}: not a table of the settings.")
    settings = Settings(
        api_address=api.address("base_address"),
        access=_read_access(api, environment),
        cvm_address=cvm.address("base_address", "https://dados.cvm.gov.br/dados/"),
        folder=path.parent / capture.text("folder", "data"),
        processes=capture.count("processes", 4),
        import_limits=limits.fill(Limits()),
        expansion_limits=limits.fill(ExpansionLimits(presentation=limits.fill(PresentationLimits()))),
        release_limits=limits.fill(ReleaseLimits()),
        send_limits=limits.fill(SendLimits()),
    )
    for table in (api, cvm, capture, limits):
        table.finish()
    return settings


def _read_access(api: "_Table", environment: Mapping[str, str]) -> str | Credentials:
    if token := environment.get("API_TOKEN"):
        api.ignore("token_address", "client_id", "scope")
        return token
    secret = environment.get("API_CLIENT_SECRET")
    if not secret:
        raise SettingsError("The environment variable API_CLIENT_SECRET is missing.")
    return Credentials(api.address("token_address"), api.text("client_id"), secret, api.text("scope", ""))


class _Table:
    """One table of the file. Each value leaves it when it is read, and what is left at the end has a wrong name."""

    def __init__(self, name: str, values: object) -> None:
        if not isinstance(values, dict):
            raise SettingsError(f"{name} should be a table.")
        self._name = name
        self._values: dict[str, Any] = values

    def text(self, key: str, default: str | None = None) -> str:
        value = self._values.pop(key, default)
        if not isinstance(value, str) or (not value and default is None):
            raise self._error(key, "should have a text")
        return value

    def address(self, key: str, default: str | None = None) -> str:
        value = self.text(key, default)
        if not value.startswith(("https://", "http://")):
            raise self._error(key, "should be an address that starts with https://")
        return value

    def count(self, key: str, default: int) -> int:
        value = self._values.pop(key, default)
        if type(value) is not int or value < 1:
            raise self._error(key, "should be a whole number, from 1 up")
        return value

    def fraction(self, key: str, default: Decimal) -> Decimal:
        value = self._values.pop(key, default)
        if type(value) not in (int, Decimal) or not Decimal(value).is_finite() or not 0 <= value <= 1:
            raise self._error(key, "should be a number from 0 to 1")
        return Decimal(value)

    def fill(self, limits: _L) -> _L:
        """The same limits, with the ones that the file changes."""
        changed: dict[str, Any] = {}
        for limit in fields(limits):
            default = getattr(limits, limit.name)
            if isinstance(default, Decimal):
                changed[limit.name] = self.fraction(limit.name, default)
            elif isinstance(default, int):
                changed[limit.name] = self.count(limit.name, default)
            else:
                changed[limit.name] = default
        return type(limits)(**changed)

    def ignore(self, *keys: str) -> None:
        for key in keys:
            self._values.pop(key, None)

    def finish(self) -> None:
        if self._values:
            raise self._error(next(iter(self._values)), "is not a setting")

    def _error(self, key: str, problem: str) -> SettingsError:
        return SettingsError(f"{self._name}.{key} {problem}.")
