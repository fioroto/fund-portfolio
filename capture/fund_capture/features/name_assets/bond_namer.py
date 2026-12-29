"""Names government bonds. The code says which bond it is, and the maturity says which issue."""

from datetime import date

from fund_capture.features.name_assets import wording
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.features.name_assets.title_case import to_title_case
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.model import AssetType, NamedAsset

_ISSUER = "Tesouro Nacional"

#: The names that the Treasury uses with the public, and the technical ones, by SELIC code.
_BONDS = {
    "210100": ("Tesouro Selic", "LFT"),
    "760199": ("Tesouro IPCA+ com juros semestrais", "NTN-B"),
    "100000": ("Tesouro Prefixado", "LTN"),
    "950199": ("Tesouro Prefixado com juros semestrais", "NTN-F"),
    "770100": ("Tesouro IGP-M+ com juros semestrais", "NTN-C"),
}


def name_bond(key: AssetKey, said: Declarations) -> NamedAsset:
    code = said.most_common(lambda declared: declared.asset_code)
    maturity_date = asset_key.maturity_date(key)
    if code in _BONDS:
        name, technical_name = _BONDS[code]
    else:
        technical_name = "Título público"
        name = to_title_case(said.most_common(lambda declared: declared.declared_name) or technical_name)
    return NamedAsset(
        key,
        AssetType.GOVERNMENT_BOND,
        _issue(name, maturity_date),
        technical_name,
        asset_code=code,
        isin=said.most_common(lambda declared: declared.isin),
        issuer=_ISSUER,
        maturity_date=maturity_date,
    )


def find_bond(code: str, maturity_date: date | None) -> str | None:
    """The name of a bond that the text of another asset mentions."""
    return _issue(_BONDS[code][0], maturity_date) if code in _BONDS else None


def _issue(name: str, maturity_date: date | None) -> str:
    return name if maturity_date is None else f"{name} {wording.day(maturity_date)}"
