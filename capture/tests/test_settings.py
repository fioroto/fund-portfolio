import re
from dataclasses import fields, replace
from decimal import Decimal
from pathlib import Path

import pytest

from fund_capture.features.expand_portfolios.look_through import ExpansionLimits
from fund_capture.features.expand_portfolios.presentation_selector import PresentationLimits
from fund_capture.features.import_portfolios.portfolio_checker import Limits
from fund_capture.features.release_portfolios.handler import ReleaseLimits
from fund_capture.features.send_portfolios.handler import SendLimits
from fund_capture.settings import Settings, SettingsError, load_settings
from fund_capture.shared.access_token import Credentials

EXAMPLE = Path(__file__).parents[1] / "settings.example.toml"
SECRET = {"API_CLIENT_SECRET": "a-secret"}
API = """
[api]
base_address = "https://api.example.com"
token_address = "https://login.example.com/token"
client_id = "fund-capture"
"""


@pytest.fixture
def path(tmp_path: Path) -> Path:
    return tmp_path / "settings.toml"


def load(path: Path, content: str) -> Settings:
    path.write_text(content, encoding="utf-8")
    return load_settings(path, SECRET)


def test_the_example_is_ready_to_use() -> None:
    settings = load_settings(EXAMPLE, SECRET)

    assert settings.cvm_address == "https://dados.cvm.gov.br/dados/"
    assert settings.folder == EXAMPLE.parent / "data"
    assert settings.access == Credentials("https://login.example.com/oauth2/token", "fund-capture", "a-secret")


def test_what_the_example_shows_after_a_hash_is_what_the_program_uses(path: Path) -> None:
    example = EXAMPLE.read_text(encoding="utf-8")
    shown, count = re.subn("^#(?=[a-z_]+ = )", "", example, flags=re.MULTILINE)
    settings = load(path, shown)

    # A setting that nobody added to the example is not in this count.
    limits = {
        *(field.name for field in fields(Limits)),
        *(field.name for field in fields(ExpansionLimits)),
        *(field.name for field in fields(PresentationLimits)),
        *(field.name for field in fields(ReleaseLimits)),
        *(field.name for field in fields(SendLimits)),
    } - {"presentation"}
    assert count == len(["scope", "cvm.base_address", "folder", "processes"]) + len(limits)
    assert replace(settings, folder=EXAMPLE.parent / "data") == load_settings(EXAMPLE, SECRET)


def test_the_file_changes_any_limit(path: Path) -> None:
    settings = load(
        path,
        f"""{API}
        [capture]
        folder = "{path.parent.as_posix()}/elsewhere"
        processes = 2
        [limits]
        max_undetailed = 0.01
        max_unavailable = 0
        max_depth = 3
        min_single_asset = 0.95
        max_blocked_at_once = 1
        """,
    )

    assert (settings.folder, settings.processes) == (path.parent / "elsewhere", 2)
    assert settings.import_limits.max_undetailed == Decimal("0.01")
    assert settings.release_limits.max_unavailable == 0
    assert settings.expansion_limits.max_depth == 3
    assert settings.expansion_limits.presentation.min_single_asset == Decimal("0.95")
    assert settings.send_limits.max_blocked_at_once == 1


@pytest.mark.parametrize(
    ("content", "message"),
    [
        (API + "[limits]\nmax_undetaled = 0.05", "limits.max_undetaled is not a setting."),
        (API + "[limits]\nmax_undetailed = 5", "limits.max_undetailed should be a number from 0 to 1."),
        (API + "[limits]\nmax_undetailed = -0.05", "limits.max_undetailed should be a number from 0 to 1."),
        (API + "[limits]\nmax_undetailed = nan", "limits.max_undetailed should be a number from 0 to 1."),
        (API + "[limits]\nmax_undetailed = true", "limits.max_undetailed should be a number from 0 to 1."),
        (API + "[limits]\nmax_depth = 0", "limits.max_depth should be a whole number, from 1 up."),
        (API + "[limits]\nmax_depth = 2.5", "limits.max_depth should be a whole number, from 1 up."),
        (API + "[capture]\nprocesses = true", "capture.processes should be a whole number, from 1 up."),
        (API + "[capture]\nfolder = 3", "capture.folder should have a text."),
        (API + "[cvm]\nbase_address = 'dados.cvm.gov.br'", "cvm.base_address should be an address that starts with"),
        (API + "[limit]\nmax_depth = 3", "limit: not a table of the settings."),
        ("capture = 3\n" + API, "capture should be a table."),
        (API.replace("client_id", "client"), "api.client_id should have a text."),
        (API.replace('"fund-capture"', '""'), "api.client_id should have a text."),
        ("", "api.base_address should have a text."),
        ("[api", "is not a TOML file"),
    ],
)
def test_says_what_is_wrong(path: Path, content: str, message: str) -> None:
    with pytest.raises(SettingsError) as error:
        load(path, content)
    assert message in str(error.value)


def test_a_file_in_another_encoding_is_not_a_settings_file(path: Path) -> None:
    path.write_bytes(b"# configura\xe7\xe3o")

    with pytest.raises(SettingsError, match="is not a TOML file"):
        load_settings(path, SECRET)


def test_the_file_and_the_secret_are_necessary(path: Path) -> None:
    with pytest.raises(SettingsError, match=r"does not exist. Copy settings.example.toml"):
        load_settings(path, SECRET)
    with pytest.raises(SettingsError, match="API_CLIENT_SECRET is missing"):
        load_settings(EXAMPLE, {})


def test_a_token_that_is_ready_replaces_the_credentials(path: Path) -> None:
    path.write_text('[api]\nbase_address = "http://127.0.0.1:5080"\n', encoding="utf-8")

    assert load_settings(path, {"API_TOKEN": "a-token"}).access == "a-token"
    assert load_settings(EXAMPLE, {"API_TOKEN": "a-token"}).access == "a-token"


def test_the_secret_never_shows_up_in_a_text() -> None:
    assert "a-secret" not in repr(load_settings(EXAMPLE, SECRET))
