"""Shortens the name of a fund, which at CVM carries what the fund is in law."""

import re

from fund_capture.features.name_assets.title_case import to_title_case

_SHORTEST_NAME = 2

#: "RESPONSABILIDADE LIMITADA", which managers shorten, misspell ("RESPOSABILIDADE") and leave in half, when the name
#: reaches a hundred letters.
_LIABILITY = r"(?:R?RESP(?!ONS[AÁ]VE)|REPONS)\w*\.?(?: ?I?LI(?:M\w*)?| ?LTDA)?|RES LIMITADA|RL"

#: What the law calls a fund, and what may start the part that has to go.
_FUND = "|".join(
    [
        r"FUNDOS?|FDOS?|FIS?|FIFE?|FIC|FICFIF?|FIM|FIA|CIC|CI|FIDCS?|FICFIDC|FIIS?|FIPS?|FIAGRO",
        r"CLASSES?(?: [UÚ]NICA| [A-Z](?= D[AEO] ))?",
        r"IE|INVESTIMENTOS? [ND]O ?EXTERIOR",
        r"INVEST(?:IMENTOS?)?(?: FINANCEIROS?)?(?= EM (?:INFRA|COTAS|A[CÇ][OÕ]ES))",
        _LIABILITY,
    ]
)

#: What the law says about it.
_ATTRIBUTE = "|".join(
    [
        r"INVESTIMENTO(?:S|EM)?|INVEST|INV|INCENTIV(?:ADOS?)?(?= DE INV)|FINANCEIROS?|COTAS|DIREITOS CREDIT[OÓ]RIOS",
        r"IMOBILI[AÁ]RIOS?|IMOB|PARTICIPA[CÇ][OÕ]ES|[IÍ]NDICE|LIMITAD[AO]|LTDA",
        r"CADEIAS (?:PRODUTIVAS )?AGROINDUSTRIAIS|CADEIAS PRODUTIVAS(?: D[OE] AGRONEG[OÓ]CIO)?",
        r"CADEIAS DO AGRONEG[OÓ]CIO",
    ]
)
_LINK = r"(?:[\s.,()\-–]+(?:DE|DO|DA|DOS|DAS|EM|NAS|NO|E))*[\s.,()\-–]+"

#: The words may come in any order. One ETF has "CLASSE DE ÍNDICE" glued to its name: "USD-BRLCLASSE DE ÍNDICE".
_LEGAL_PART = re.compile(
    r"(?:(?<![^\W_])(?<!&)|(?=CLASSE DE ÍNDICE))(?:(?:DE|DO|EM|NAS)\s+)*"
    rf"(?:{_FUND})(?:{_LINK}(?:{_FUND}|{_ATTRIBUTE}))*(?![^\W_])\.?(?:\s+(?:DE|DO|DA|EM)(?=\s))?",
    re.IGNORECASE,
)
_SPACES = re.compile(r"[\s\-–]*\s[\s\-–]*")


def without_legal_part(name: str) -> str:
    """Turns "ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA" into "iShares Ibovespa"."""
    shorter = _SPACES.sub(" ", _LEGAL_PART.sub(" ", name)).strip(" -–.,")
    return to_title_case(shorter if len(shorter) >= _SHORTEST_NAME else name)
