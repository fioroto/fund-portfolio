"""The price of each share in the month, as most funds declare it.

On the same day the same share has a single price, so a line with another price has a wrong quantity or a wrong value.
"""

from collections import Counter, defaultdict
from decimal import Decimal

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.records import IdentifiedAsset, Position
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType

_MIN_OBSERVATIONS = 3
_MANY_OBSERVATIONS = 10
_ISSUER_CODE_LENGTH = 4
_SHARE_APPLICATIONS = frozenset({Application.SHARE, Application.BORROWED_SHARE})
_SHARE_TYPES = frozenset({AssetType.STOCK, AssetType.UNIT, AssetType.BDR, AssetType.SUBSCRIPTION_RIGHT})


class SharePrices:
    def __init__(self, max_difference: Decimal) -> None:
        """Two prices are the same when they differ by no more than ``max_difference``, a fraction."""
        self._max_difference = float(max_difference)
        self._observations: defaultdict[AssetKey, list[float]] = defaultdict(list)
        self._medians: dict[AssetKey, float | None] = {}
        self._shares: defaultdict[str, dict[AssetKey, IdentifiedAsset]] = defaultdict(dict)
        self._issuer_codes: defaultdict[Cnpj, Counter[str]] = defaultdict(Counter)

    def observe(self, position: Position) -> None:
        asset = position.asset
        if not asset.code or len(asset.code) <= _ISSUER_CODE_LENGTH:
            return
        price = _price(position)
        if price is None:
            return
        key = asset_key.underlying(asset.key)
        self._observations[key].append(price)
        self._medians.pop(key, None)
        if asset_key.held_fund(key):
            return
        issuer_code = asset.code[:_ISSUER_CODE_LENGTH]
        shares = self._shares[issuer_code]
        if key not in shares:
            shares[key] = asset._replace(key=key)
        if position.issuer:
            self._issuer_codes[position.issuer][issuer_code] += 1

    def identify(self, position: Position) -> Position:
        """Finds the share of a line that has no code.

        Such as "BTGP BANCO UNIT" filed as a subscription receipt among the other assets: it is the only one of that
        company with that price. When none or several have it, the line stays as declared. The quota of a fund needs no
        code: the CNPJ is enough.
        """
        if position.asset.code or not position.issuer:
            return position
        price = _price(position)
        if price is None or asset_key.held_fund(asset_key.underlying(position.asset.key)):
            return position
        issuer_code = self._find_issuer_code(position.issuer)
        if issuer_code is None:
            return position
        matches = [share for share in self._shares[issuer_code].values() if self._has_price(share.key, price)]
        if len(matches) != 1:
            return position
        share = matches[0]
        is_short = asset_key.is_short(position.asset.key)
        return position._replace(
            asset=share._replace(key=asset_key.to_short(share.key)) if is_short else share,
            application=Application.SHARE if position.application is Application.OTHER else position.application,
        )

    def confirms(self, position: Position) -> bool:
        """Whether the quantity of the position agrees with its value. Without a price to compare, it does."""
        price = _price(position)
        if price is None:
            return True
        median = self._median(asset_key.underlying(position.asset.key))
        return median is None or self._are_equal(price, median)

    def refutes(self, position: Position) -> bool:
        """Whether many funds agree on another price.

        Warrants and the receipts of foreign shares do not count: they trade so little that each manager makes its own
        price.
        """
        return (
            position.asset.type in (AssetType.STOCK, AssetType.UNIT)
            and not self.confirms(position)
            and len(self._observations[asset_key.underlying(position.asset.key)]) >= _MANY_OBSERVATIONS
        )

    def _find_issuer_code(self, issuer: Cnpj) -> str | None:
        """The letters of a company.

        Most lines have the code and not the company. The first four letters of the code are the same in every share of
        a company, and the few lines that have both tell which letters are whose.
        """
        codes = self._issuer_codes.get(issuer)
        return min(codes, key=lambda code: (-codes[code], code)) if codes else None

    def _has_price(self, asset: AssetKey, price: float) -> bool:
        median = self._median(asset)
        return median is not None and self._are_equal(price, median)

    def _are_equal(self, price: float, median: float) -> bool:
        return abs(price / median - 1) <= self._max_difference

    def _median(self, asset: AssetKey) -> float | None:
        if asset not in self._medians:
            prices = sorted(self._observations.get(asset, ()))
            self._medians[asset] = prices[len(prices) // 2] if len(prices) >= _MIN_OBSERVATIONS else None
        return self._medians[asset]


def _price(position: Position) -> float | None:
    if not position.quantity or not position.value:
        return None
    if position.application not in _SHARE_APPLICATIONS and position.asset.type not in _SHARE_TYPES:
        return None
    return abs(float(position.value) / float(position.quantity))
