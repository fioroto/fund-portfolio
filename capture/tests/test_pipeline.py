"""The whole program, from the files of CVM to what the API receives."""

from collections.abc import Callable
from dataclasses import replace
from datetime import date
from decimal import Decimal
from pathlib import Path
from typing import Any

import pytest

from fund_capture import pipeline
from fund_capture.features.release_portfolios.handler import ReleaseLimits
from fund_capture.settings import Settings, load_settings
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.http_client import HttpClient
from tests.support.cda_excerpt import BOVA11, FEEDER_FUND, IVVB11, MASTER_FUND, CdaExcerpt
from tests.support.fake_api import CLIENT_ID, CLIENT_SECRET, FakeApi
from tests.support.fake_cvm import FakeCvm

TODAY = date(2026, 12, 25)
OCTOBER, NOVEMBER, DECEMBER = date(2026, 10, 31), date(2026, 11, 30), date(2026, 12, 31)
NEW_ETF = Cnpj("68910788000107")
CASH_FUND = Cnpj("09215250000113")

FUND_CONFID = (
    "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;"
    "TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC"
)
ETF_CONFID = FUND_CONFID.replace("DT_COMPTC;", "DT_COMPTC;ID_DOC;")


class Program:
    def __init__(self, cvm: FakeCvm, api: FakeApi, settings: Settings) -> None:
        self.cvm = cvm
        self.api = api
        self.settings = settings

    def follow(self, *funds: str) -> None:
        """Adds funds to the list."""
        self.api.funds += [{"cnpj": cnpj, "ticker": None, "name": None} for cnpj in funds]

    def run(self, today: date = TODAY) -> list[str]:
        """Forgets what was sent before, so that a test looks only at the last run."""
        self.api.received.clear()
        self.cvm.forget_requests()
        return pipeline.run(self.settings, today)

    def sent(self) -> set[tuple[str, str]]:
        return set(self.api.received)

    def read(self, cnpj: Cnpj, month: date = NOVEMBER) -> dict[str, Any]:
        return self.api.portfolios[cnpj, month.isoformat()]

    def status(self, cnpj: Cnpj, month: date = NOVEMBER) -> str:
        """As "Hidden until 2027-02-28"."""
        content = self.api.portfolios.get((cnpj, month.isoformat()), {"blockReason": "Not registered"})
        until = content.get("hiddenUntil")
        return f"{content.get('blockReason', 'Released')}{f' until {until}' if until else ''}"

    def largest(self, cnpj: Cnpj) -> dict[str, Any]:
        holding: dict[str, Any] = self.read(cnpj)["holdings"][0]
        return holding


@pytest.fixture
def program(
    cvm: FakeCvm, cvm_address: str, api: FakeApi, api_address: str, tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> Program:
    """CVM has the same excerpt in every month, and the list is empty."""
    monkeypatch.setattr(pipeline, "HttpClient", lambda: HttpClient(timeout=5, retry_delays=(0, 0, 0)))
    path = tmp_path / "settings.toml"
    path.write_text(
        f"""
        [api]
        base_address = "{api_address}"
        token_address = "{api_address}/token"
        client_id = "{CLIENT_ID}"
        [cvm]
        base_address = "{cvm_address}"
        [capture]
        processes = 1
        """,
        encoding="utf-8",
    )
    cvm.publish_excerpts(TODAY)
    return Program(cvm, api, load_settings(path, {"API_CLIENT_SECRET": CLIENT_SECRET}))


def hide_in_master(value: str, left: str) -> CdaExcerpt:
    """The master fund hides shares, and declares what is left."""
    return (
        CdaExcerpt()
        .replace("80340631.35", left)
        .add_line("cda_fi_CONFID", FUND_CONFID)
        .add_line(
            "cda_fi_CONFID",
            f"CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Ações;0.00;0.00;{value};;2027-02-28",
        )
    )


def test_registers_names_weights_and_the_funds_inside_opened(program: Program) -> None:
    program.follow(IVVB11, FEEDER_FUND)

    assert program.run() == []

    assert len(program.sent()) == 2 * 12
    ivvb11, feeder = program.read(IVVB11), program.read(FEEDER_FUND)
    assert [(holding["assetName"], holding["weight"]) for holding in ivvb11["holdings"]] == [
        ("iShares Core SP500", "99.873317"),
        ("Caixa e valores a liquidar", "0.126683"),
    ]
    assert (ivvb11["presentation"], ivvb11["displayUntil"]) == ("SingleAsset", "2027-04-30")
    assert (feeder["presentation"], len(feeder["holdings"])) == ("Holdings", 16)

    # The master is open, and the cash fund that both hold is not in the file.
    weights = [
        (holding.get("heldFundCnpj", holding.get("assetCode")), round(Decimal(holding.get("weight", 0)), 2))
        for holding in feeder["holdings"]
    ]
    assert (CASH_FUND, Decimal("47.26")) in weights
    assert ("PETR4", Decimal("1.65")) in weights
    assert MASTER_FUND not in dict(weights)
    parts = [feeder["hiddenPercentage"], feeder["undetailedPercentage"]]
    parts += [holding.get("weight", 0) for holding in feeder["holdings"]]
    assert sum(map(Decimal, parts)) == 100


def test_running_again_downloads_and_sends_nothing(program: Program) -> None:
    program.follow(IVVB11, FEEDER_FUND)
    program.run()

    assert program.run() == []

    assert (program.cvm.sent, program.sent()) == ([], set())


def test_a_correction_sends_only_the_portfolio_that_changed(program: Program) -> None:
    program.follow(IVVB11, FEEDER_FUND)
    program.run()
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().replace("8272629586.85", "8272629586.95"))

    assert program.run() == []

    assert program.sent() == {(IVVB11, "2026-11-30")}
    assert program.largest(IVVB11)["marketValue"] == "8272629586.95"


def test_a_correction_in_the_master_changes_the_feeder(program: Program) -> None:
    def petrobras() -> str:
        holdings = program.read(FEEDER_FUND)["holdings"]
        (value,) = (holding["marketValue"] for holding in holdings if holding.get("assetCode") == "PETR4")
        return str(value)

    program.follow(FEEDER_FUND)
    program.run()
    before = petrobras()
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().replace(";2831891.00;", ";2831991.00;"))

    assert program.run() == []

    assert (before, petrobras()) == ("435205.13", "435220.5")


def test_a_master_that_stops_adding_up_is_no_longer_opened(program: Program) -> None:
    program.follow(FEEDER_FUND)
    program.run()
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().replace("80340631.35", "8034063.13"))

    assert program.run() == []

    assert program.status(FEEDER_FUND) == "Released"
    assert program.largest(FEEDER_FUND)["heldFundCnpj"] == MASTER_FUND


def test_a_portfolio_opens_when_the_manager_stops_hiding_it(program: Program) -> None:
    program.follow(FEEDER_FUND, IVVB11)
    program.cvm.publish_month(NOVEMBER, hide_in_master("50000000.00", left="30340631.35"))

    assert program.run() == []
    assert program.status(FEEDER_FUND) == "Hidden until 2027-02-28"
    assert program.read(FEEDER_FUND)["blockDetail"] == "29.11 % of the portfolio is hidden."
    assert program.status(FEEDER_FUND, OCTOBER) == "Released"

    # CVM remakes the month on the day.
    program.cvm.publish_month(NOVEMBER, CdaExcerpt())
    assert program.run() == []
    assert program.sent() == {(FEEDER_FUND, "2026-11-30")}
    assert program.status(FEEDER_FUND) == "Released"


def test_an_etf_that_hides_everything_says_until_when(program: Program) -> None:
    program.follow(IVVB11, NEW_ETF)
    program.cvm.publish_month(
        NOVEMBER,
        CdaExcerpt()
        .remove_fund(IVVB11)
        .add_line("cda_fie_CONFID", ETF_CONFID)
        .add_line(
            "cda_fie_CONFID",
            "CLASSES FIIM;19.909.560/0001-91;ISHARES S&P 500;2026-11-30;1400000;"
            "Investimento no Exterior;;;8272629586;;2027-02-28",
        )
        .add_line(
            "cda_fie_CONFID",
            "CLASSES FIIM;68.910.788/0001-07;LETO IDEX CDI MARGEM;2026-11-30;1400623;"
            "Debêntures;;;148076321;;2027-01-29",
        ),
    )

    assert program.run() == []

    assert program.status(IVVB11) == "Hidden until 2027-02-28"
    assert program.status(IVVB11, OCTOBER) == "Released"

    # It has no other month: before the first portfolio of a fund there is nothing to say.
    assert program.status(NEW_ETF) == "Hidden until 2027-01-29"
    assert program.status(NEW_ETF, OCTOBER) == "Not registered"


def test_a_portfolio_that_stops_adding_up_is_blocked_with_the_reason(program: Program) -> None:
    program.follow(IVVB11, BOVA11)
    program.run()
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().replace("8272629586.85", "4000000000.00"))

    assert program.run() == []

    assert program.sent() == {(IVVB11, "2026-11-30")}
    assert {name: value for name, value in program.read(IVVB11).items() if name.startswith("block")} == {
        "blockReason": "Rejected",
        "blockDetail": "The weights add up to 48.42 % of the net asset value.",
    }
    assert "holdings" not in program.read(IVVB11)


def test_only_the_second_month_without_a_portfolio_counts_as_not_delivered(program: Program) -> None:
    program.follow(BOVA11, IVVB11)
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().remove_fund(IVVB11))
    assert program.run() == []
    assert (program.status(BOVA11), program.status(IVVB11)) == ("Released", "Not registered")

    program.cvm.publish_month(DECEMBER, CdaExcerpt().remove_fund(IVVB11))
    program.cvm.publish("fca_cia_aberta_2027.zip", b"")
    assert program.run(date(2027, 1, 15))

    assert (program.status(BOVA11, DECEMBER), program.status(IVVB11, DECEMBER)) == ("Released", "Not registered")
    assert program.status(IVVB11) == "NotDelivered"


def test_a_late_master_leaves_the_feeder_waiting(program: Program) -> None:
    program.follow(FEEDER_FUND, IVVB11)
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().remove_fund(MASTER_FUND))
    assert program.run() == []
    assert program.status(FEEDER_FUND) == "Not registered"

    program.cvm.publish_month(NOVEMBER, CdaExcerpt())
    assert program.run() == []
    assert program.status(FEEDER_FUND) == "Released"


def test_the_screen_knows_when_the_file_does_not_say_which_assets_these_are(program: Program) -> None:
    # Some managers write a number and the broker in the place of the name, and nothing else says what the asset is.
    program.follow(IVVB11)
    program.cvm.publish_month(
        NOVEMBER,
        CdaExcerpt().replace(";9000032;;2014-04-28;;;ISHARES CORE SP500;", ";82;;2014-04-28;;;BROKERNAMECU;"),
    )
    assert program.run() == []
    assert program.read(IVVB11)["presentation"] == "Unidentified"

    program.cvm.publish_month(NOVEMBER, CdaExcerpt())
    assert program.run() == []
    assert program.read(IVVB11)["presentation"] == "SingleAsset"


def test_a_number_in_the_place_of_the_name_is_the_ticker_of_the_month_before(program: Program) -> None:
    ticker = ";9000032;;2014-04-28;;;ISHARES CORE SP500;"
    program.follow(IVVB11)
    program.cvm.publish_month(OCTOBER, CdaExcerpt().replace(ticker, ";IVV;;2014-04-28;;;9000032;"))
    program.cvm.publish_month(
        NOVEMBER,
        CdaExcerpt()
        .replace(ticker, ";9000032;;2014-04-28;;;VANECK AGRIBUSINESS;")
        .add_line(
            "cda_fi_BLC_7",
            "CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Investimento no Exterior;Fundos Offshore;N;"
            "Para negociação;;;;;1;100.00;;;;;ISHARES CORE S&P 500 ETF;;28;ESTADOS UNIDOS DA AMÉRICA;;;IVV US;N;;;;;;",
        ),
    )

    assert program.run() == []

    largest = program.largest(IVVB11)
    assert (largest["assetName"], largest["assetDescription"]) == ("iShares Core S&P 500 ETF", "IVV, ETF no exterior")


def test_a_new_fund_in_the_list_gets_its_months_without_downloading_anything(program: Program) -> None:
    program.follow(IVVB11)
    program.run()
    program.follow(BOVA11)

    assert program.run() == []

    assert program.cvm.sent == []
    assert ({cnpj for cnpj, _ in program.sent()}, len(program.sent())) == ({BOVA11}, 12)


def test_a_name_that_changes_in_the_list_changes_on_the_screen(program: Program) -> None:
    program.follow(FEEDER_FUND)
    program.run()
    assert "Nome da Lista" not in [holding["assetName"] for holding in program.read(FEEDER_FUND)["holdings"]]

    program.follow("09.215.250/0001-13")
    program.api.funds[-1]["name"] = "Nome da Lista"
    assert program.run() == []

    assert program.largest(FEEDER_FUND)["assetName"] == "Nome da Lista"


def test_what_is_not_in_the_files_has_no_record(program: Program) -> None:
    program.follow(BOVA11, "00000000000191", "TO BE DEFINED")

    assert program.run() == []

    assert {cnpj for cnpj, _ in program.sent()} == {BOVA11}


def test_an_empty_list_is_a_problem(program: Program) -> None:
    program.follow("TO BE DEFINED")

    assert program.run() == ["The list of funds is empty."]

    assert program.cvm.sent == []


def test_a_problem_with_the_companies_does_not_hold_the_portfolios_back(program: Program) -> None:
    program.follow(BOVA11)
    program.run()
    names = [holding["assetName"] for holding in program.read(BOVA11)["holdings"]]
    assert "Petrobras" in names

    program.cvm.publish("fca_cia_aberta_2026.zip", b"<!DOCTYPE html>")
    program.cvm.publish_month(NOVEMBER, CdaExcerpt().replace("16983742312.35", "16983742319.35"))
    (failure,) = program.run()

    assert failure.startswith("fca_cia_aberta_2026.zip was refused")
    assert program.sent() == {(BOVA11, "2026-11-30")}
    assert [holding["assetName"] for holding in program.read(BOVA11)["holdings"]] == names


@pytest.mark.parametrize("break_cvm", [FakeCvm.answer_nothing, lambda cvm: cvm.publish("cda_fi_202611.zip", b"<html>")])
def test_works_with_what_is_already_here_when_cvm_has_problems(
    program: Program, break_cvm: Callable[[FakeCvm], None]
) -> None:
    program.follow(IVVB11)
    program.run()
    break_cvm(program.cvm)
    program.follow(BOVA11)

    assert program.run() != []

    assert len(program.sent()) == 12
    assert program.status(BOVA11) == "Released"


def test_what_the_api_did_not_take_goes_in_the_next_run(program: Program) -> None:
    program.follow(IVVB11, BOVA11)
    program.api.refused_funds.add(BOVA11)
    assert len(program.run()) == 12
    assert {cnpj for cnpj, _ in program.sent()} == {IVVB11}

    program.api.refused_funds.clear()
    assert program.run() == []

    assert ({cnpj for cnpj, _ in program.sent()}, len(program.sent())) == ({BOVA11}, 12)


def test_a_stricter_limit_takes_the_portfolio_back(program: Program) -> None:
    program.follow(FEEDER_FUND, IVVB11)
    program.cvm.publish_month(NOVEMBER, hide_in_master("17086996.08", left="63253635.27"))
    program.run()
    assert program.status(FEEDER_FUND) == "Released until 2027-02-28"

    limits = ReleaseLimits(max_unavailable=Decimal("0.05"))
    program.settings = replace(program.settings, release_limits=limits)
    assert program.run() == []

    assert program.status(FEEDER_FUND) == "Hidden until 2027-02-28"


def test_a_month_that_left_the_window_stays_as_it_was(program: Program) -> None:
    program.follow(IVVB11)
    program.run()
    before = dict(program.api.portfolios)

    program.cvm.publish_month(DECEMBER, CdaExcerpt())
    program.run(date(2027, 1, 15))

    assert program.sent() == {(IVVB11, "2026-12-31")}
    assert program.api.portfolios.items() >= before.items()
    assert len(program.api.portfolios) == 13
