"""The program and the API agree. FakeApi also checks against the contract everything that the tests send."""

import json
from enum import StrEnum

import pytest

from fund_capture.shared.model import AssetType, BlockReason, HoldingKind, Presentation
from tests.support.contract import find_error, read_words
from tests.support.fake_api import TOKEN, FakeApi
from tests.support.local_server import Request

#: All the money on its way in or out goes as a single line of cash.
NEVER_SENT = {AssetType.RECEIVABLE, AssetType.PAYABLE}


@pytest.mark.parametrize("words", [AssetType, BlockReason, HoldingKind, Presentation])
def test_the_api_knows_the_words_of_the_program(words: type[StrEnum]) -> None:
    assert set(words) - NEVER_SENT == read_words(words.__name__)


def test_the_stand_in_answers_like_the_api(api: FakeApi) -> None:
    api.portfolios["10406511000161", "2026-11-30"] = {"isReleased": True, "contentHash": "0" * 64}

    answer = api.answer(Request("GET", "/portfolios", {"Authorization": f"Bearer {TOKEN}"}, b""))

    [portfolio] = json.loads(answer.body)
    assert find_error("RegisteredPortfolio", portfolio) is None


def test_the_stand_in_refuses_what_the_api_refuses(api: FakeApi) -> None:
    headers = {"Authorization": f"Bearer {TOKEN}"}
    body = json.dumps({"fundName": "ISHARES IBOVESPA", "isReleased": "yes"}).encode()

    answer = api.answer(Request("PUT", "/funds/10406511000161/portfolios/2026-11-30", headers, body))

    assert answer.status == 400
    assert not api.portfolios
