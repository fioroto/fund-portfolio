"""The shares, quotas and debentures that the funds declared in the month.

Managers disagree about some of them: they file a share as "other", with the code in the text, as in
"BPAC11 - BANCO BTG PACTUAL SA - BPAC11", or write the CNPJ of the exchange next to the code of a fund. Each code is
what most lines say it is, unless the list of funds has it.
"""

import re
from collections import Counter, defaultdict
from collections.abc import Iterable

from fund_capture.features.import_portfolios.application import Application
from fund_capture.features.import_portfolios.records import IdentifiedAsset, Position
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, ListedFund

_ISSUER_CODE_LENGTH = 4
_LISTED = frozenset(
    {AssetType.STOCK, AssetType.UNIT, AssetType.BDR, AssetType.ETF, AssetType.FUND, AssetType.DEBENTURE}
)
_MAY_BE_QUOTA = frozenset(
    {AssetType.STOCK, AssetType.UNIT, AssetType.SUBSCRIPTION_RIGHT, AssetType.ETF, AssetType.FUND}
)

#: The whole text is the code, or it is what comes after the last hyphen.
_CODE = re.compile(r"^(?:.* - )?(?P<code>[A-Z][A-Z0-9]{3}[A-Z0-9]?\d)$", re.IGNORECASE)


class KnownAssets:
    def __init__(self, listed_funds: Iterable[ListedFund]) -> None:
        """``listed_funds`` are the funds of the list that delivered in the month."""
        self._listed_funds: dict[str, IdentifiedAsset] = {}
        for fund in listed_funds:
            if fund.ticker:
                asset = IdentifiedAsset(asset_key.fund(fund.cnpj), AssetType.FUND, fund.ticker)
                self._listed_funds.setdefault(fund.ticker, asset)
        self._assets: defaultdict[str, dict[AssetKey, IdentifiedAsset]] = defaultdict(dict)
        self._lines: Counter[tuple[str, AssetKey]] = Counter()
        self._issuer_codes: defaultdict[AssetKey, Counter[str]] = defaultdict(Counter)

    def observe(self, asset: IdentifiedAsset, lines: int = 1) -> None:
        """Counts lines about an asset."""
        if not asset.code or asset.type not in _LISTED:
            return
        key = asset_key.underlying(asset.key)
        self._assets[asset.code].setdefault(key, asset._replace(key=key))
        self._lines[asset.code, key] += lines
        self._issuer_codes[key][_issuer_code(asset.code)] += lines

    def identify(self, position: Position) -> Position:
        """The position with the asset that its code stands for, or the same one when there is nothing to correct."""
        if position.application in (Application.OTHER, Application.OTHER_LIABILITY):
            return self._identify_by_text(position)
        asset = self.identify_asset(position.asset)
        return position if asset is position.asset else position._replace(asset=asset)

    def identify_asset(self, declared: IdentifiedAsset) -> IdentifiedAsset:
        """The quota of a fund appears with its CNPJ, without any, and with the CNPJ of another company."""
        if declared.type not in _MAY_BE_QUOTA:
            return declared
        asset = self._find(declared.code)
        if asset is None or asset.type is AssetType.DEBENTURE or asset.key == asset_key.underlying(declared.key):
            return declared
        return declared._replace(key=asset_key.to_short(asset.key) if asset_key.is_short(declared.key) else asset.key)

    def _identify_by_text(self, position: Position) -> Position:
        if position.asset.code or not position.asset.name:
            return position
        match = _CODE.match(position.asset.name)
        asset = self._find(match["code"].upper()) if match else None
        if asset is None:
            return position
        is_debenture = asset.type is AssetType.DEBENTURE
        if position.application is Application.OTHER:
            return position._replace(
                asset=asset, application=Application.DEBENTURE if is_debenture else Application.SHARE
            )
        if is_debenture:
            return position
        short = asset._replace(key=asset_key.to_short(asset.key))
        return position._replace(asset=short, application=Application.BORROWED_SHARE)

    def _find(self, code: str | None) -> IdentifiedAsset | None:
        if not code:
            return None
        if listed := self._listed_funds.get(code):
            return listed
        candidates = self._assets.get(code)
        if candidates is None:
            return None
        owners = [key for key in candidates if self._is_owner(key, code)]
        if not owners:
            return IdentifiedAsset(asset_key.equity(code), AssetType.FUND, code)
        best = min(owners, key=lambda key: (-self._lines[code, key], asset_key.held_fund(key) is None, key))
        return candidates[best]

    def _is_owner(self, key: AssetKey, code: str) -> bool:
        """All the codes of a fund start with the same four letters.

        A CNPJ that comes with the letters of several funds is the one of the exchange, unless most of its lines agree
        on the letters.
        """
        lines = self._issuer_codes[key]
        return lines[_issuer_code(code)] * 2 > lines.total()


def _issuer_code(code: str) -> str:
    """The letters that a code shares with the others of its issuer. Managers may type less than that in its place."""
    return code[:_ISSUER_CODE_LENGTH]
