"""Names what trades on the Brazilian exchange: shares, units, BDRs, rights, and quotas known only by the ticker."""

from fund_capture.features.name_assets import free_text, wording
from fund_capture.features.name_assets.company_directory import (
    ISSUER_CODE_LENGTH,
    CompanyDirectory,
    find_short_names,
)
from fund_capture.features.name_assets.company_name import without_legal_form
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.features.name_assets.fund_directory import Fund, FundDirectory
from fund_capture.features.name_assets.title_case import to_title_case
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, NamedAsset


class ShareNamer:
    def __init__(self, companies: CompanyDirectory, funds: FundDirectory) -> None:
        self._companies = companies
        self._funds = funds

    def name(self, key: AssetKey, said: Declarations) -> NamedAsset:
        code = said.most_common(lambda declared: declared.asset_code)
        if code is None:
            return self._name_without_code(key, said)

        isin = said.most_common(lambda declared: declared.isin)
        asset_type, kind = _classify(code, said)
        description = f"{code}, {kind}"
        if asset_type in (AssetType.UNIT, AssetType.SUBSCRIPTION_RIGHT) and (fund := self._funds.find_by_ticker(code)):
            if asset_type is AssetType.UNIT:
                return name_quota(key, fund, code)._replace(isin=isin)
            return NamedAsset(key, asset_type, fund.name, description, asset_code=code, isin=isin)

        short_name = next(iter(find_short_names(said)), None)
        if asset_type is AssetType.BDR:
            issuer = to_title_case(short_name) if short_name else None
            return NamedAsset(key, asset_type, issuer or code, description, asset_code=code, isin=isin, issuer=issuer)

        company = self._companies.find_by_code(code, isin)
        fallback = to_title_case(without_legal_form(short_name)) if short_name else code
        return NamedAsset(
            key,
            asset_type,
            company.name if company else fallback,
            description,
            asset_code=code,
            isin=isin,
            issuer=company.name if company else None,
            sector=company.sector if company and asset_type is not AssetType.SUBSCRIPTION_RIGHT else None,
        )

    def _name_without_code(self, key: AssetKey, said: Declarations) -> NamedAsset:
        """Shares outside the exchange, and those whose code the manager did not write."""
        is_right = said.type is AssetType.SUBSCRIPTION_RIGHT
        kind = "direito ou recibo de subscrição" if is_right else "ação sem código"
        text = said.most_common(lambda declared: declared.declared_name)
        cnpj = said.most_common(lambda declared: declared.issuer_cnpj)
        if company := self._companies.find_by_cnpj(cnpj) or self._companies.find_by_name(text):
            description = wording.join(text, kind)
            return NamedAsset(key, said.type, company.name, description, issuer=company.name, sector=company.sector)
        name = "Não identificado" if text is None else free_text.to_name(text)
        return NamedAsset(key, said.type, name, wording.join(kind), is_identified=text is not None)


def name_quota(key: AssetKey, fund: Fund, code: str | None) -> NamedAsset:
    if code:
        description = f"{code}, {fund.kind}"
    else:
        description = fund.kind if fund.type is AssetType.ETF else f"Cota de {fund.kind}"
    return NamedAsset(key, fund.type, fund.name, description, asset_code=code, held_fund_cnpj=fund.cnpj)


def _classify(code: str, said: Declarations) -> tuple[AssetType, str]:
    """The number at the end of the code tells what the paper is.

    Managers cannot be trusted: the same unit is filed as a common share by some and as a subscription receipt by
    others.
    """
    match int(code[ISSUER_CODE_LENGTH:]):
        case 39:
            return AssetType.BDR, "BDR de ETF"
        case suffix if suffix > 30 or said.type is AssetType.BDR:
            return AssetType.BDR, "BDR"
        case 3:
            return AssetType.STOCK, "ação ordinária"
        case 4 | 5 | 6 | 7 | 8:
            return AssetType.STOCK, "ação preferencial"
        case 11:
            return AssetType.UNIT, "unit"
        case 1 | 2 | 12:
            return AssetType.SUBSCRIPTION_RIGHT, "direito de subscrição"
        case _:
            return AssetType.SUBSCRIPTION_RIGHT, "recibo de subscrição"
