"""Chooses the name of an issuer that is not a public company, out of what the funds call it."""

import re

from fund_capture.features.name_assets.company_name import without_legal_form
from fund_capture.features.name_assets.declarations import Declarations
from fund_capture.features.name_assets.title_case import to_title_case
from fund_capture.shared.model import Declaration

#: The systems of the managers cut the names at these sizes: "BANCO C6 CONSIG".
_CUT_LENGTHS = (15, 30)

#: What a manager writes when nobody filled in the issuer. In some files the accents became question marks.
_UNDEFINED = re.compile(r"^\W*A DEFINIR|^SEM DEFINI", re.IGNORECASE)

#: What the issuer does, or what it was called: "PORTOSEG S/A - CREDITO, FINANCIAMENTO E INVESTIMENTO", "MERCADO CREDITO
#: SO. CR. FINAN. E IN", "NBC BANK BRASIL SA BANCO MULTIPLO", "BCO ORIGINAL AGRONEG - EX JBS BCO S".
_ACTIVITY = re.compile(
    r"\s*[-–,]\s*(?:(?:SOCIEDADE|COOPERATIVA|COOP|SOC)\.? DE )?(?:CR[EÉ]D(?:ITO)?\b|FINANC|EX ).*$"
    r"|\s+(?:SO|SOC|SOCIEDADE)\b\.? (?:DE )?CR.*$"
    r"|[\s\-–]+BANCO M[UÚ]LTIPLO$",
    re.IGNORECASE,
)


def choose(said: Declarations) -> str | None:
    name = said.most_common(lambda declared: _clean(declared.issuer_name))
    if name is None:
        return None

    def is_cut(declared: Declaration) -> bool:
        text = declared.issuer_name
        return text is not None and len(text) in _CUT_LENGTHS and _clean(text) == name

    def longer(declared: Declaration) -> str | None:
        other = _clean(declared.issuer_name)
        return other if other and len(other) > len(name) and other.startswith(name) else None

    whole = said.most_common(longer) if said.most_common(lambda declared: is_cut(declared) or None) else None
    return to_title_case(whole or name)


def _clean(text: str | None) -> str | None:
    if text is None or not text.strip() or _UNDEFINED.search(text):
        return None
    return without_legal_form(_ACTIVITY.sub("", text.upper())) or None
