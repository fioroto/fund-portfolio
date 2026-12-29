from decimal import Decimal

import pytest

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.records import Position
from fund_capture.features.import_portfolios.share_prices import SharePrices
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj, parse_cnpj
from tests.support.cda_lines import classify, line

BTG_PACTUAL = Cnpj("30306294000145")
VALE = Cnpj("33592510000154")
BRADESCO = Cnpj("60746948000112")
BPAC11 = asset_key.equity("BPAC11")


def declare(
    value: Decimal | float,
    quantity: Decimal | float,
    issuer: Cnpj | None,
    *,
    application: Application = Application.SHARE,
    code: str | None = None,
    security_type: str = "Recibo de subscrição",
) -> Position:
    return classify(
        line(
            application,
            quantity=quantity,
            market_value=value,
            security_type="Ação ordinária" if code else security_type,
            code=code,
            description=None if code else "BTGP BANCO UNIT",
            issuer_cnpj=issuer,
        )
    )


def observe_three_times(prices: SharePrices, code: str, price: str, issuer: Cnpj | None) -> None:
    for fund in range(1, 4):
        prices.observe(declare(Decimal(price) * fund, fund, issuer, code=code))


@pytest.fixture
def prices() -> SharePrices:
    prices = SharePrices(max_difference=Decimal("0.005"))
    observe_three_times(prices, "BPAC11", "47.10", BTG_PACTUAL)
    observe_three_times(prices, "BPAC3", "23.50", BTG_PACTUAL)
    observe_three_times(prices, "BPAC5", "11.80", BTG_PACTUAL)
    observe_three_times(prices, "VALE3", "47.10", VALE)
    return prices


def test_a_line_without_code_is_the_share_of_that_company_with_that_price(prices: SharePrices) -> None:
    position = prices.identify(declare(4_712_000, 100_000, BTG_PACTUAL, application=Application.OTHER))

    assert (position.asset.key, position.asset.code, position.application) == (BPAC11, "BPAC11", Application.SHARE)
    assert (position.value, position.quantity) == (4_712_000, 100_000)


def test_a_borrowed_share_stays_on_the_other_side(prices: SharePrices) -> None:
    position = prices.identify(declare(47_100, 1_000, BTG_PACTUAL, application=Application.BORROWED_SHARE))

    assert (position.asset.key, position.value) == (asset_key.to_short(BPAC11), -47_100)


@pytest.mark.parametrize(
    ("price", "issuer"),
    [
        ("48.10", "30306294000145"),
        ("1.25", "30306294000145"),
        ("47.10", "60746948000112"),
        ("47.10", None),
    ],
)
def test_any_other_price_or_company_stays_as_declared(prices: SharePrices, price: str, issuer: str | None) -> None:
    position = declare(Decimal(price) * 1_000, 1_000, parse_cnpj(issuer))

    assert prices.identify(position) is position


def test_two_shares_with_the_same_price_say_nothing(prices: SharePrices) -> None:
    observe_three_times(prices, "BPAC12", "47.05", BTG_PACTUAL)
    position = declare(47_100, 1_000, BTG_PACTUAL)

    assert prices.identify(position) is position


def test_a_share_that_never_comes_with_its_company_counts_too(prices: SharePrices) -> None:
    # In December 2025 the share of Americanas cost 5.13, and its warrant 5.12. Only the warrant came with the CNPJ.
    americanas = Cnpj("00776574000156")
    observe_three_times(prices, "AMER11", "5.12", americanas)
    observe_three_times(prices, "AMER3", "5.13", None)
    position = declare(5_130, 1_000, americanas)

    assert prices.identify(position) is position


def test_a_warrant_may_have_the_price_of_the_share(prices: SharePrices) -> None:
    position = declare(47_100, 1_000, BTG_PACTUAL, security_type="Bônus de subscrição")

    assert prices.identify(position) is position


def test_a_wrong_company_next_to_a_code_does_not_hide_the_others(prices: SharePrices) -> None:
    prices.observe(declare(41, 1, BTG_PACTUAL, code="PETR4"))

    assert prices.identify(declare(47_100, 1_000, BTG_PACTUAL)).asset.key == BPAC11


def test_two_lines_are_not_enough_to_know_a_price(prices: SharePrices) -> None:
    for _ in range(2):
        prices.observe(declare(15, 1, BRADESCO, code="BBDC4"))
    position = declare(15_000, 1_000, BRADESCO)

    assert prices.identify(position) is position
