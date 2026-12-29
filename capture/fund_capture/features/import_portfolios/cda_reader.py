"""Reads the monthly zip of CVM: the funds of the list, the funds inside them, and their assets."""

from collections.abc import Collection, Sequence
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from pathlib import Path

from fund_capture.features.import_portfolios.asset_classifier import AssetClassifier
from fund_capture.features.import_portfolios.cda_archive import CdaArchive
from fund_capture.features.import_portfolios.declared_assets import DeclaredAssets
from fund_capture.features.import_portfolios.followed_funds import find_followed_funds
from fund_capture.features.import_portfolios.known_assets import KnownAssets
from fund_capture.features.import_portfolios.records import DeclaredPortfolio
from fund_capture.features.import_portfolios.share_prices import SharePrices
from fund_capture.shared import asset_key
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.cvm_files import InvalidFileError, open_zip
from fund_capture.shared.model import Declaration, ListedFund


@dataclass(frozen=True, slots=True)
class CdaMonth:
    """What the zip of one month says about the funds that are followed and about the assets they hold."""

    reference_date: date
    portfolios: Sequence[DeclaredPortfolio]

    #: Each declaration, and how many funds make it.
    declarations: Sequence[tuple[Declaration, int]]
    share_prices: SharePrices


def read_month(path: Path, period: str, fund_list: Collection[ListedFund], max_price_difference: Decimal) -> CdaMonth:
    """Raises InvalidFileError when the zip is damaged or is not in the expected format."""
    with open_zip(path) as files:
        archive = CdaArchive(files, period)
        listed = {fund.cnpj for fund in fund_list}
        held_funds = list(archive.read_held_funds())
        followed = find_followed_funds((fund.cnpj for fund in fund_list), archive.funds, held_funds)
        portfolios = {cnpj: DeclaredPortfolio(archive.funds[cnpj], archive.reference_date) for cnpj in followed}
        classifier = AssetClassifier(archive.funds, {held for _, held in held_funds})
        declared_assets = DeclaredAssets()
        known_assets = KnownAssets(fund for fund in fund_list if fund.cnpj in archive.funds)
        prices = SharePrices(max_price_difference)

        def find_portfolio(fund: Cnpj) -> DeclaredPortfolio | None:
            """Every fund with positions has a net asset value.

            If one of the list does not, CVM changed its files, and the fund would look as if it had not delivered.
            """
            if fund not in portfolios and fund in listed:
                raise InvalidFileError(f"The zip has positions of {fund}, and not its net asset value.")
            return portfolios.get(fund)

        for line in archive.read_lines(portfolios.keys()):
            position = classifier.classify(line)
            declared_assets.add(line.fund, line.asset, position.asset)
            known_assets.observe(position.asset)
            prices.observe(position)
            if portfolio := find_portfolio(line.fund):
                portfolio.positions.append(position)

        for hidden_line in archive.read_hidden_lines():
            if portfolio := find_portfolio(hidden_line.fund):
                portfolio.hidden_lines.append(hidden_line)

    for portfolio in portfolios.values():
        portfolio.positions = [known_assets.identify(prices.identify(position)) for position in portfolio.positions]
    held_assets = {
        asset_key.underlying(position.asset.key)
        for portfolio in portfolios.values()
        for position in portfolio.positions
    }
    declarations = list(declared_assets.select(held_assets, known_assets))
    return CdaMonth(archive.reference_date, list(portfolios.values()), declarations, prices)
