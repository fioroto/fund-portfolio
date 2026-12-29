from decimal import Decimal

import pytest

from fund_capture.features.name_assets import interest_rate


def number(text: str | None) -> Decimal | None:
    return None if text is None else Decimal(text)


def describe(
    index: str | None = None, percentage: str | None = None, spread: str | None = None, fixed_rate: str | None = None
) -> str | None:
    return interest_rate.describe(index, number(percentage), number(spread), number(fixed_rate))


@pytest.mark.parametrize(
    ("index", "percentage", "spread", "expected"),
    [
        ("DI1", "100", "1.4", "DI + 1,40% a.a."),
        ("DI1", "102.9", "0", "102,9% do DI"),
        ("DI1", "110", "0.24", "110% do DI + 0,24% a.a."),
        ("DI1", "100", None, "100% do DI"),
        ("IAP", "100", "6.5", "IPCA + 6,50% a.a."),
        ("SEL", "100", "1.17", "Selic + 1,17% a.a."),
    ],
)
def test_says_the_index_and_what_is_paid_above_it(
    index: str, percentage: str, spread: str | None, expected: str
) -> None:
    assert describe(index, percentage, spread) == expected


def test_a_percentage_that_the_manager_wrote_twice_counts_once() -> None:
    assert describe("DI1", "102.9", "102.9") == "102,9% do DI"


@pytest.mark.parametrize(("rate", "expected"), [("14.838", "14,84% a.a."), ("14.125", "14,13% a.a.")])
def test_a_fixed_rate_has_no_index(rate: str, expected: str) -> None:
    assert describe(fixed_rate=rate) == expected


@pytest.mark.parametrize(
    ("index", "percentage", "spread", "fixed_rate"),
    [
        ("DI1", "100", "717", None),
        ("DI1", "2", "0", None),
        ("OUT", "100", "7.34", None),
        (None, None, None, "0"),
        (None, None, None, "1017.5"),
        (None, None, None, None),
    ],
)
def test_says_nothing_when_the_number_cannot_be_a_rate(
    index: str | None, percentage: str | None, spread: str | None, fixed_rate: str | None
) -> None:
    assert describe(index, percentage, spread, fixed_rate) is None
