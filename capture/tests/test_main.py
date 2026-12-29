"""``python -m fund_capture`` in a process of its own, as in production."""

import os
import subprocess
import sys
from datetime import date
from pathlib import Path

import pytest

from fund_capture.shared.cvm_catalog import MONTHS
from tests.support.cda_excerpt import BOVA11, IVVB11
from tests.support.fake_api import CLIENT_ID, CLIENT_SECRET, FakeApi
from tests.support.fake_cvm import FakeCvm

ROOT = Path(__file__).parents[1]


@pytest.fixture
def settings(cvm_address: str, api_address: str, tmp_path: Path) -> Path:
    path = tmp_path / "settings.toml"
    path.write_text(
        f"""
        [api]
        base_address = "{api_address}"
        token_address = "{api_address}/token"
        client_id = "{CLIENT_ID}"
        [cvm]
        base_address = "{cvm_address}"
        """,
        encoding="utf-8",
    )
    return path


def run(*arguments: str | Path, secret: str = CLIENT_SECRET) -> subprocess.CompletedProcess[str]:
    return subprocess.run(  # noqa: S603
        [sys.executable, "-W", "error", "-m", "fund_capture", *arguments],
        cwd=ROOT,
        env={**os.environ, "API_CLIENT_SECRET": secret, "PYTHONIOENCODING": "utf-8"},
        capture_output=True,
        encoding="utf-8",
        timeout=60,
        check=False,
    )


def test_leaves_with_0_when_everything_works(settings: Path, cvm: FakeCvm, api: FakeApi) -> None:
    cvm.publish_excerpts(date.today())  # noqa: DTZ011 - at midnight both days have the files
    api.funds = [{"cnpj": BOVA11, "ticker": "BOVA11"}, {"cnpj": IVVB11, "ticker": "IVVB11"}]

    result = run("--settings", settings)

    assert (result.returncode, result.stderr) == (0, "")
    assert f"INFO {2 * MONTHS} portfolios sent, of {2 * MONTHS}: {2 * MONTHS} Released." in result.stdout
    assert len(api.portfolios) == 2 * MONTHS
    assert (settings.parent / "data").is_dir()


def test_leaves_with_1_when_something_fails(settings: Path) -> None:
    empty_list = run("--settings", settings)
    wrong_secret = run("--settings", settings, secret="another")

    assert (empty_list.returncode, empty_list.stderr) == (1, "")
    assert "ERROR The list of funds is empty." in empty_list.stdout
    assert wrong_secret.returncode == 1
    assert "ERROR The access to the API was refused: status 400" in wrong_secret.stdout


def test_leaves_with_2_when_the_settings_are_wrong(tmp_path: Path) -> None:
    result = run("--settings", tmp_path / "nothing.toml")

    assert (result.returncode, result.stdout) == (2, "")
    assert "nothing.toml does not exist. Copy settings.example.toml and fill it in." in result.stderr


def test_explains_itself() -> None:
    result = run("--help")

    assert result.returncode == 0
    assert "Reads the portfolios of funds that CVM publishes" in result.stdout
