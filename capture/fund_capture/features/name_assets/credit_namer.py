"""Names debentures, bank deposits and private credit: what the paper is and who owes the money."""

from fund_capture.features.name_assets import free_text, interest_rate, wording
from fund_capture.features.name_assets.company_directory import CompanyDirectory
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, NamedAsset

_UNNAMED_TYPE = "Outros"

#: How each type of CVM is called on the screen. The others already come as they are known, such as CRA.
_KINDS = {
    "CDB/ RDB": "CDB",
    "CDB Vinculado": "CDB",
    "Letra de Câmbio/ Letra Hipotecária/ Letra Imobiliária": "Título bancário",
    "Certificado de recebíveis imobiliários": "CRI",
    "Outros Certificados de Recebíveis": "Certificado de recebíveis",
    "Nota Promissória/ Commercial Paper/ Export Note": "Nota comercial",
}


class CreditNamer:
    def __init__(self, companies: CompanyDirectory) -> None:
        self._companies = companies

    def name_debenture(self, key: AssetKey, said: Declarations) -> NamedAsset:
        code = said.most_common(lambda declared: declared.asset_code)
        isin = said.most_common(lambda declared: declared.isin)
        company = (self._companies.find_by_code(code, isin) if code else None) or self._companies.find_issuer(said)
        issuer = company.name if company else None
        maturity_date = said.most_common(lambda declared: declared.maturity_date) or free_text.find_date(
            said.most_common(lambda declared: declared.declared_name)
        )
        return NamedAsset(
            key,
            AssetType.DEBENTURE,
            f"Debênture {issuer or code or 'não identificada'}",
            wording.join(code if issuer else None, None if code else _find_rate(said), wording.maturity(maturity_date)),
            asset_code=code,
            isin=isin,
            issuer=issuer,
            maturity_date=maturity_date,
            is_identified=(issuer or code) is not None,
        )

    def name_deposit_or_credit(self, key: AssetKey, said: Declarations) -> NamedAsset:
        security_type = said.most_common(lambda declared: declared.security_type)
        if security_type is None or security_type == _UNNAMED_TYPE:
            kind = "Título bancário" if said.type is AssetType.BANK_DEPOSIT else "Título de crédito"
        else:
            kind = _KINDS.get(security_type, security_type)
        company = self._companies.find_issuer(said)
        issuer = company.name if company else None
        maturity_date = said.most_common(lambda declared: declared.maturity_date)
        return NamedAsset(
            key,
            said.type,
            f"{kind} {issuer}" if issuer else kind,
            wording.join(
                None if issuer else "emissor não informado", _find_rate(said), wording.maturity(maturity_date)
            ),
            issuer=issuer,
            maturity_date=maturity_date,
            is_identified=issuer is not None,
        )


def _find_rate(said: Declarations) -> str | None:
    """The rate is part of the key of these assets, so all the declarations agree on it."""
    return said.most_common(
        lambda declared: interest_rate.describe(
            declared.index_code, declared.index_percentage, declared.spread, declared.fixed_rate
        )
    )
