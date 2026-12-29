"""Rounding. Python rounds a Decimal half to even, which is what sums and weights use."""

from decimal import ROUND_HALF_UP, Decimal


def round_half_up(value: Decimal, digits: int) -> Decimal:
    """Rounds as people do on paper, for the numbers that are read: 0.125 becomes 0.13."""
    exponent = value.as_tuple().exponent
    if isinstance(exponent, int) and exponent >= -digits:
        return value
    return value.quantize(Decimal(1).scaleb(-digits), ROUND_HALF_UP)
