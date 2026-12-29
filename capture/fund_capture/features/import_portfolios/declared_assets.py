"""Gathers what the funds say about each asset, counting how many of them say the same."""

from collections import defaultdict
from collections.abc import Iterator, Set

from fund_capture.features.import_portfolios.known_assets import KnownAssets
from fund_capture.features.import_portfolios.records import CdaAsset, IdentifiedAsset
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration

#: A single line of the screen for every fund: nothing to describe.
_WITHOUT_NAME = frozenset({AssetType.REPO, AssetType.CASH, AssetType.RECEIVABLE, AssetType.PAYABLE})
_QUOTAS = frozenset({AssetType.FUND, AssetType.ETF})
_SHARES = frozenset({AssetType.STOCK, AssetType.UNIT, AssetType.BDR, AssetType.SUBSCRIPTION_RIGHT})
_ALWAYS_USEFUL = frozenset({AssetType.STOCK, AssetType.UNIT, AssetType.BDR, AssetType.DEBENTURE, AssetType.FOREIGN})


class DeclaredAssets:
    def __init__(self) -> None:
        self._declared_by: defaultdict[tuple[CdaAsset, IdentifiedAsset], set[Cnpj]] = defaultdict(set)

    def add(self, fund: Cnpj, line: CdaAsset, asset: IdentifiedAsset) -> None:
        if asset.type not in _WITHOUT_NAME:
            self._declared_by[line, asset].add(fund)

    def select(self, held_assets: Set[AssetKey], known_assets: KnownAssets) -> Iterator[tuple[Declaration, int]]:
        """What is said about the assets that the portfolios hold, and about every share, debenture and foreign ticker.

        The more funds describe them, the better the name and the company that come out of it. The number is how many
        funds say it.
        """
        declared_by: defaultdict[Declaration, set[Cnpj]] = defaultdict(set)
        for (line, asset), funds in self._declared_by.items():
            declared_by[_describe(line, asset)] |= funds
        for declared, funds in declared_by.items():
            identified = IdentifiedAsset(declared.asset_key, declared.asset_type, declared.asset_code)
            key = known_assets.identify_asset(identified).key
            if key in held_assets or (declared.asset_code and declared.asset_type in _ALWAYS_USEFUL):
                yield declared._replace(asset_key=key), len(funds)


def _describe(line: CdaAsset, asset: IdentifiedAsset) -> Declaration:
    """Keeps only the columns that mean something for the type, so that equal declarations are counted together."""
    declaration = Declaration(
        asset_key.underlying(asset.key),
        asset.type,
        security_type=line.security_type or None,
        asset_code=asset.code,
        isin=line.isin,
        declared_name=asset.name,
    )
    if asset.type in _QUOTAS:
        return declaration
    if asset.type is AssetType.FOREIGN:
        return declaration._replace(maturity_date=line.maturity_date, country=line.country)
    declaration = declaration._replace(issuer_cnpj=line.issuer_cnpj, issuer_name=line.issuer_name)
    if asset.type in _SHARES:
        return declaration
    return declaration._replace(
        start_date=line.start_date if asset.type is AssetType.DEBENTURE else None,
        maturity_date=line.maturity_date,
        index_code=line.index_code,
        index_percentage=line.index_percentage,
        spread=line.spread,
        fixed_rate=line.fixed_rate,
    )
