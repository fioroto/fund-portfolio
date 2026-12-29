"""Gives every asset a name.

Starts from zero in every run: one more month of declarations, or a company that changes its name at CVM, may change
the best name for an asset of any month.
"""

from collections.abc import Iterable, Sequence

from fund_capture.features.name_assets.asset_name_builder import AssetNameBuilder
from fund_capture.features.name_assets.declarations import Statement
from fund_capture.features.name_assets.fund_directory import KnownFund
from fund_capture.features.name_assets.numbered_assets import find_tickers
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, ImportedMonth, Issuer, ListedFund, NamedAsset


def name_assets(
    months: Sequence[ImportedMonth], issuers: Iterable[Issuer], fund_list: Iterable[ListedFund]
) -> dict[AssetKey, NamedAsset]:
    """Names every asset that some portfolio holds, and the line that takes the place of others on the screen."""
    months = sorted(months, key=lambda month: month.reference_date)
    held = {holding.asset_key for month in months for portfolio in month.portfolios for holding in portfolio.holdings}
    builder = AssetNameBuilder(
        _merge_declarations(months), issuers, _find_known_funds(months, fund_list), find_tickers(months)
    )
    return {key: builder.name(key) for key in sorted(held | {asset_key.NET_CASH})}


def _merge_declarations(months: Iterable[ImportedMonth]) -> list[Statement]:
    """What the funds said in all the months, in chronological order, with equal words counted together."""
    statements: dict[Declaration, Statement] = {}
    for month in months:
        for declared, fund_count in month.declarations:
            # Abroad each lot has a date of its own. The maturity that means something is in the key.
            is_foreign = declared.asset_type is AssetType.FOREIGN
            words = declared._replace(start_date=None, maturity_date=None if is_foreign else declared.maturity_date)
            earlier = statements.get(words)
            total = fund_count + (earlier.fund_count if earlier else 0)
            statements[words] = Statement(words, month.reference_date, total)
    return list(statements.values())


def _find_known_funds(months: Iterable[ImportedMonth], fund_list: Iterable[ListedFund]) -> list[KnownFund]:
    """The funds of the list and the ones that deliver at CVM, with the name of the latest month."""
    known: dict[Cnpj, KnownFund] = {fund.cnpj: KnownFund(fund.cnpj, fund.ticker, fund.name) for fund in fund_list}
    for month in months:
        for portfolio in month.portfolios:
            fund = known.get(portfolio.cnpj) or KnownFund(portfolio.cnpj)
            known[portfolio.cnpj] = fund._replace(cvm_name=portfolio.fund_name, is_etf=portfolio.is_etf)
    return list(known.values())
