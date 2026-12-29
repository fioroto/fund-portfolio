from collections.abc import Sequence
from datetime import date

from fund_capture.features.name_assets.declarations import Declarations, Statement
from fund_capture.shared import asset_key
from fund_capture.shared.model import AssetType, Declaration

OCTOBER, NOVEMBER = date(2026, 10, 31), date(2026, 11, 30)


def say(name: str | None, month: date, funds: int) -> Statement:
    declared = Declaration(asset_key.equity("AXIA3"), AssetType.STOCK, asset_code="AXIA3", declared_name=name)
    return Statement(declared, month, funds)


def latest(statements: Sequence[Statement]) -> str | None:
    return Declarations(statements).latest(lambda declared: declared.declared_name)


def most_common(statements: Sequence[Statement]) -> str | None:
    return Declarations(statements).most_common(lambda declared: declared.declared_name)


def test_the_name_in_use_is_the_one_of_the_latest_month() -> None:
    statements = [
        say("ELETROBRAS", OCTOBER, 500),
        say("AXIA ENERGIA", NOVEMBER, 80),
        say("ELETROBRAS", OCTOBER, 20),
        say(None, NOVEMBER, 900),
    ]
    said = Declarations(statements)

    assert (latest(statements), most_common(statements)) == ("AXIA ENERGIA", "ELETROBRAS")
    assert (said.fund_count, said.last_reference_date) == (1500, NOVEMBER)


def test_two_names_with_almost_the_same_votes_are_rivals() -> None:
    said = Declarations(
        [
            say("CELUL IRANI", NOVEMBER, 60),
            say("IRANI", NOVEMBER, 40),
            say("IRANI PAPEL", NOVEMBER, 10),
            say("RIGESA", OCTOBER, 90),
        ]
    )

    assert said.latest_with_rivals(lambda declared: declared.declared_name) == ["CELUL IRANI", "IRANI"]


def test_a_tie_always_has_the_same_winner() -> None:
    statements = [say("VALE S.A.", NOVEMBER, 5), say("VALE", NOVEMBER, 5), say("VALF", NOVEMBER, 5)]

    assert most_common(statements) == most_common(statements[::-1]) == latest(statements[::-1]) == "VALE"


def test_nobody_said_anything() -> None:
    nothing = Declarations()

    assert nothing.latest(lambda declared: declared.declared_name) is None
    assert nothing.most_common(lambda declared: declared.maturity_date) is None
    assert nothing.type is AssetType.OTHER
