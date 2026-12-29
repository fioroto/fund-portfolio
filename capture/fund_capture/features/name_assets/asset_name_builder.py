"""Builds the name, the description, the issuer and the sector of every asset that some portfolio holds."""

from collections import defaultdict
from collections.abc import Iterable, Mapping, Sequence

from fund_capture.features.name_assets import free_text, wording
from fund_capture.features.name_assets.bond_namer import name_bond
from fund_capture.features.name_assets.company_directory import CompanyDirectory
from fund_capture.features.name_assets.credit_namer import CreditNamer
from fund_capture.features.name_assets.declarations import Declarations, Statement
from fund_capture.features.name_assets.derivative_namer import DerivativeNamer, name_swap
from fund_capture.features.name_assets.foreign_namer import name_foreign
from fund_capture.features.name_assets.fund_directory import FundDirectory, KnownFund
from fund_capture.features.name_assets.fund_name import without_legal_part
from fund_capture.features.name_assets.share_namer import ShareNamer, name_quota
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, Issuer, NamedAsset

#: What has a single line on the screen, whatever the fund.
_FIXED = {
    key: NamedAsset(key, asset_type, name, description)
    for key, asset_type, name, description in [
        (asset_key.REPO, AssetType.REPO, "Operação compromissada", "Lastro em título público"),
        (asset_key.CASH, AssetType.CASH, "Caixa", "Dinheiro em conta"),
        (
            asset_key.NET_CASH,
            AssetType.CASH,
            "Caixa e valores a liquidar",
            "Dinheiro em conta, valores a receber e a pagar",
        ),
        (asset_key.RECEIVABLE, AssetType.RECEIVABLE, "Valores a receber", None),
        (asset_key.PAYABLE, AssetType.PAYABLE, "Valores a pagar", None),
        (asset_key.OTHER_LIABILITY, AssetType.PAYABLE, "Outras obrigações", None),
    ]
}


class AssetNameBuilder:
    def __init__(
        self,
        statements: Sequence[Statement],
        issuers: Iterable[Issuer],
        known_funds: Iterable[KnownFund],
        tickers: Mapping[AssetKey, AssetKey],
    ) -> None:
        """``tickers`` has the key with the ticker of what is known only by a number."""
        said_of: defaultdict[AssetKey, list[Statement]] = defaultdict(list)
        for statement in statements:
            said_of[statement.declared.asset_key].append(statement)
        self._assets = {key: Declarations(said) for key, said in said_of.items()}
        self._tickers = tickers
        self._companies = CompanyDirectory(issuers, self._assets.values(), statements)
        self._funds = FundDirectory(known_funds, self._assets, statements)
        self._shares = ShareNamer(self._companies, self._funds)
        self._credit = CreditNamer(self._companies)
        self._derivatives = DerivativeNamer(self._companies, self._funds)

    def name(self, key: AssetKey) -> NamedAsset:
        """A short position has the name of the asset, and says that it is short."""
        asset = self._name_underlying(asset_key.underlying(key))
        if not asset_key.is_short(key):
            return asset
        return asset._replace(asset_key=key, asset_description=wording.join(asset.asset_description, "posição vendida"))

    def _name_underlying(self, key: AssetKey) -> NamedAsset:
        if key in _FIXED:
            return _FIXED[key]
        said = self._assets.get(key) or Declarations()
        cnpj = asset_key.held_fund(key)
        if cnpj and (fund := self._funds.find_by_cnpj(cnpj)):
            return name_quota(key, fund, fund.ticker)

        match said.type:
            case AssetType.STOCK | AssetType.UNIT | AssetType.BDR | AssetType.SUBSCRIPTION_RIGHT | AssetType.ETF:
                return self._shares.name(key, said)
            case AssetType.FUND:
                return self._name_fund_without_cnpj(key, said)
            case AssetType.GOVERNMENT_BOND:
                return name_bond(key, said)
            case AssetType.FOREIGN if key in self._tickers:
                return self._name_underlying(self._tickers[key])._replace(asset_key=key)
            case AssetType.FOREIGN:
                return name_foreign(key, said)
            case AssetType.DEBENTURE:
                return self._credit.name_debenture(key, said)
            case AssetType.BANK_DEPOSIT | AssetType.PRIVATE_CREDIT:
                return self._credit.name_deposit_or_credit(key, said)
            case AssetType.OPTION:
                return self._derivatives.name_option(key, said)
            case AssetType.FUTURE:
                return self._derivatives.name_future(key, said)
            case AssetType.FORWARD:
                return self._derivatives.name_forward(key, said)
            case AssetType.SWAP:
                return name_swap(key, said)
            case _:
                return self._name_other(key, said)

    def _name_fund_without_cnpj(self, key: AssetKey, said: Declarations) -> NamedAsset:
        if said.most_common(lambda declared: declared.asset_code):
            return self._shares.name(key, said)
        name = said.latest(lambda declared: declared.declared_name)
        shown = without_legal_part(name) if name else "Fundo não identificado"
        return NamedAsset(key, AssetType.FUND, shown, "Cota de fundo", is_identified=name is not None)

    def _name_other(self, key: AssetKey, said: Declarations) -> NamedAsset:
        """What managers file under "others".

        A single word, such as "DEBENTURE", needs the issuer to mean something.
        """
        declared_name = said.most_common(lambda declared: declared.declared_name)
        text = free_text.to_name(declared_name) if declared_name else None
        company = self._companies.find_issuer(said)
        issuer = company.name if company else None
        if text is None:
            name = issuer or "Não identificado"
        elif issuer and issuer != text and text.isalpha():
            name = f"{text} {issuer}"
        else:
            name = text
        return NamedAsset(
            key,
            AssetType.OTHER,
            name,
            "Outros ativos" if issuer is None or issuer in name else issuer,
            issuer=issuer,
            is_identified=(text or issuer) is not None,
        )
