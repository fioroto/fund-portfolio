"""CVM writes most names in capital letters, and many without accents. The screen shows them the way people write."""

import re
from collections.abc import Sequence

from fund_capture.shared.plain_text import without_accents

_LONGEST_ACRONYM = 3

#: In lower case, unless they come first or last.
_PARTICLES = frozenset("DE DO DA DOS DAS E EM NO NA NOS NAS POR COM PARA OF AND THE FOR IN TO EX".split())

#: "RENT A CAR" has a particle, and "CLASS A" has a letter that tells one class from another.
_WORDS_BEFORE_LETTER = frozenset(
    "CLASS CLASSE CL CLS SUBCLASSE SERIE SERIES SHARE SHARES FUND FUNDO SP SEG PORT FEEDER".split()
)

#: Words of up to three letters that are not acronyms: first the Portuguese ones, and then the English ones.
_SHORT_WORDS = frozenset(
    "ACO BOA BOM CIA COM DEB EST FIN GAS IND INV LAR LIM LOG LUZ MAR MEL MEZ NAO OI PAN PAR PRE REC RIO SAO SEN SER "
    "SID SOL SUB SUL TEC UM VIA "
    "ACC AIR ALL ALT AS AT BAY BIG BIO BOX BY CAP CAR CO COS DAY ECO ELI EQ EXT FED FUN INC INT IT KEY LTD MAX NEO "
    "NEW NOW NU OFF OIL ON ONE OPT OUT OWN PRO RED SEA SEG SKY SUN TOP TWO UP VAN VOL WE YUM".split()
)

#: Acronyms and brands that the general rule gets wrong.
_BRANDS = {
    word.upper(): word
    for word in (
        "ABRDN ACWI ARX BNDES CEEE EAFE FIDC FTSE IABR IBRX IDIV IFIX IFNC IMAT IPCA ITBR LBMA MSCI MVIS NEOS NYSE "
        "PIBB PIMCO REIT UCITS iShares VanEck KraneShares ProShares WisdomTree REITs ETFs ADRs SpA".split()
    )
}

#: Words that lose the accent in many names, by the word without it. Only those that no other language writes without
#: the accent: "America" and "Junior" stay out, because of "Bank of America".
_ACCENTED_WORDS = {
    without_accents(word.upper()): word
    for word in (
        "Açúcar Agrícola Agronegócio Água Águas Amazônia Ceará Comércio Concessionária Crédito Créditos Debênture "
        "Debêntures Econômica Elétrica Energética Ginástica Goiás Imobiliária Imobiliário Imobiliários Índice "
        "Indústria Itaú Itaúsa Logística Multiestratégia Não Paraná Petróleo Previdência Público Públicos Química "
        "Recebíveis São Saúde Série Serviços Siderúrgica Título Títulos União Veículos".split()
    )
}

#: Letters and digits. An underscore is neither.
_TOKEN = re.compile(r"[^\W_]+")
_ROMAN_NUMERAL = re.compile(r"X{0,3}(?:IX|IV|V?I{0,3})")

#: "GERACAO" is "GERAÇÃO": Portuguese has no other word with these endings.
_LOST_TILDE = re.compile(r"(?:CAO|COES|SAO|SOES)$")
_TILDES = {"CAO": "ÇÃO", "COES": "ÇÕES", "SAO": "SÃO", "SOES": "SÕES"}


def to_title_case(text: str) -> str:
    words = [word for word in text.split(" ") if word]
    return " ".join(
        word.lower() if _is_particle(words, index) else _TOKEN.sub(_spell, word) for index, word in enumerate(words)
    )


def _is_particle(words: Sequence[str], index: int) -> bool:
    if index in (0, len(words) - 1):
        return False
    word = words[index].upper()
    return word in _PARTICLES or (word == "A" and without_accents(words[index - 1].upper()) not in _WORDS_BEFORE_LETTER)


def _spell(token: re.Match[str]) -> str:
    text = token[0].upper()
    plain = without_accents(text)
    before = token.string[token.start() - 1] if token.start() else " "
    if before in "'’":
        return _capitalize(text)

    # "AMAZON.COM"
    if before == "." and len(text) > 1 and token.start() > 1:
        return text.lower()
    if plain in _BRANDS:
        return _BRANDS[plain]
    if text == plain and plain in _ACCENTED_WORDS:
        return _ACCENTED_WORDS[plain]
    return text if _is_acronym(text, plain) else _capitalize(_LOST_TILDE.sub(lambda match: _TILDES[match[0]], text))


def _is_acronym(text: str, plain: str) -> bool:
    if any(letter.isdecimal() for letter in text) or _ROMAN_NUMERAL.fullmatch(text):
        return True
    has_vowel = any(letter in "AEIOU" for letter in plain)
    is_short = len(text) <= _LONGEST_ACRONYM and text == plain
    return plain not in _SHORT_WORDS and (not has_vowel or is_short)


def _capitalize(text: str) -> str:
    return text[:1] + text[1:].lower()
