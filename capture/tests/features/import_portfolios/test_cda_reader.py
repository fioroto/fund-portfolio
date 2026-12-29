"""Reads the real excerpt and compares it with what the managers declared."""

import re
from collections.abc import Callable
from datetime import date
from decimal import Decimal
from pathlib import Path

import pytest

from fund_capture.features.import_portfolios.cda_reader import CdaMonth, read_month
from fund_capture.features.import_portfolios.portfolio_checker import Limits, check_portfolio
from fund_capture.features.import_portfolios.records import DeclaredPortfolio
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.cvm_files import InvalidFileError
from fund_capture.shared.model import AssetType, Declaration, ListedFund, Portfolio
from tests.support.cda_excerpt import (
    BOVA11,
    DEBENTURE_ETF,
    FEEDER_FUND,
    IVVB11,
    MASTER_FUND,
    SHORT_TREASURY_ETF,
    CdaExcerpt,
)

HIDDEN_ETF_HEADER = (
    "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;ID_DOC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;"
    "VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC"
)
HIDDEN_FUND_HEADER = HIDDEN_ETF_HEADER.replace("ID_DOC;", "")
FEEDER_LINE = "CLASSES - FIF;13.143.665/0001-04;WM OPT FEEDER I;2026-11-30"
OLD_EXCHANGE = asset_key.fund(Cnpj("02584094000119"))

Read = Callable[..., CdaMonth]


@pytest.fixture
def read(tmp_path: Path) -> Read:
    def read(excerpt: CdaExcerpt | bytes, *funds: str, period: str = "202611") -> CdaMonth:
        path = tmp_path / "month.zip"
        path.write_bytes(excerpt if isinstance(excerpt, bytes) else excerpt.to_zip())
        listed = funds or (BOVA11, IVVB11, SHORT_TREASURY_ETF, DEBENTURE_ETF, FEEDER_FUND)
        return read_month(path, period, [ListedFund(Cnpj(cnpj)) for cnpj in listed], Limits().max_price_difference)

    return read


def find(month: CdaMonth, cnpj: str) -> DeclaredPortfolio:
    (portfolio,) = (portfolio for portfolio in month.portfolios if portfolio.fund.cnpj == cnpj)
    return portfolio


def check(month: CdaMonth, cnpj: str) -> Portfolio:
    return check_portfolio(find(month, cnpj), month.share_prices, None, Limits())


def declarations_of(month: CdaMonth, key: str) -> list[Declaration]:
    return [declaration for declaration, _ in month.declarations if declaration.asset_key == key]


def test_every_portfolio_of_the_excerpt_closes(read: Read) -> None:
    month = read(CdaExcerpt())

    assert (month.reference_date, len(month.portfolios)) == (date(2026, 11, 30), 6)
    for declared in month.portfolios:
        portfolio = check(month, declared.fund.cnpj)
        assert portfolio.rejection_reason is None
        total = sum((holding.weight or Decimal(0) for holding in portfolio.holdings), Decimal(0))
        assert abs(100 - total) <= Decimal("0.5")


def test_ivvb11_is_a_single_foreign_etf(read: Read) -> None:
    portfolio = check(read(CdaExcerpt()), IVVB11)

    assert [(holding.asset_key, str(holding.weight)) for holding in portfolio.holdings] == [
        ("FOREIGN|9000032|ISHARES CORE SP500", "99.873317"),
        ("CASH", "0.142940"),
        ("RECEIVABLE", "0.016793"),
        ("PAYABLE", "-0.033050"),
    ]


def test_bova11_adds_the_lent_shares_to_its_own(read: Read) -> None:
    portfolio = check(read(CdaExcerpt()), BOVA11)

    # 1.84 % in the portfolio and 2.70 % lent.
    weights = {holding.asset_key: holding.weight for holding in portfolio.holdings}
    assert weights[asset_key.equity("PETR3")] == Decimal("4.535216")
    assert [key.removeprefix("EQUITY|") for key in weights][:9] == [
        *("ITUB4", "VALE3", "PETR4", "AXIA3", "PETR3", "SBSP3", "ITSA4", "B3SA3", "BBDC4")
    ]


def test_a_share_filed_as_other_adds_to_the_same_share_filed_properly(read: Read) -> None:
    # This ETF files its own BPAC11 as "Outras aplicações", and the lent one as a subscription receipt.
    month = read(CdaExcerpt(), "06323688000127")

    (portfolio,) = month.portfolios
    assert [position.asset.key for position in portfolio.positions] == [asset_key.equity("BPAC11")] * 2
    assert sum(position.value for position in portfolio.positions) == 34_772_336
    assert all(map(month.share_prices.confirms, portfolio.positions))


def test_a_share_without_its_code_is_found_by_the_company_and_the_price(read: Read) -> None:
    # This ETF calls the unit of a bank a subscription receipt, and leaves the code out.
    etf = (
        "CLASSES FIIM;34.606.480/0001-50;BB ETF IBOVESPA FUNDO DE ÍNDICE RESPONSABILIDADE LIMITADA;2026-11-30;1399654;"
        "2792264685.76"
    )
    unit = (
        "Outras aplicações;Recibo de subscrição;N;Para negociação;0.000000;0.00;40194.000000;2232022.03;"
        "1326685.000000;81126787.75;;;;BTGP BANCO UNIT;;PJ;30306294000145;BCO BTG PACTUAL SA;;;;;;;"
    )
    month = read(CdaExcerpt().add_line("cda_fie", f"{etf};{unit}"), "34606480000150")

    ((position,),) = (portfolio.positions for portfolio in month.portfolios)
    assert (position.asset.key, position.value) == (asset_key.equity("BPAC11"), Decimal("81126787.75"))
    assert declarations_of(month, asset_key.equity("BPAC11"))


def test_each_maturity_of_a_government_bond_is_a_line(read: Read) -> None:
    holdings = check(read(CdaExcerpt()), SHORT_TREASURY_ETF).holdings

    assert sorted(holding.asset_key for holding in holdings[:5]) == [
        "BOND|210100|2027-03-01",
        "BOND|210100|2027-09-01",
        "BOND|210100|2028-03-01",
        "BOND|210100|2028-09-01",
        "BOND|210100|2029-03-01",
    ]
    assert [round(holding.weight or 0) for holding in holdings[:5]] == [20] * 5
    assert asset_key.REPO in {holding.asset_key for holding in holdings}


def test_the_master_is_followed_because_a_fund_of_the_list_holds_it(read: Read) -> None:
    month = read(CdaExcerpt())

    quota = check(month, FEEDER_FUND).holdings[0]
    assert (quota.asset_key, round(quota.weight or 0, 2)) == ("FUND|20485420000112", Decimal("99.49"))
    assert find(month, MASTER_FUND)


def test_other_funds_tell_the_isin_and_the_short_name_that_the_etf_does_not_give(read: Read) -> None:
    month = read(CdaExcerpt())

    assert any(
        declaration.isin == "BRBBASACNOR3" and declaration.declared_name
        for declaration in declarations_of(month, "EQUITY|BBAS3")
    )
    assert any(declaration.isin for declaration in declarations_of(month, "BOND|210100|2028-09-01"))
    assert any(
        declaration.start_date == date(2023, 8, 11) and declaration.maturity_date
        for declaration in declarations_of(month, "DEBENTURE|RENTA5")
    )


def test_what_the_funds_say_goes_to_the_asset_that_the_code_stands_for(read: Read) -> None:
    # A FIDC wrote the CNPJ of the old exchange as a fund, and an ETF wrote it next to the codes of two real estate
    # funds that it lent.
    quota = "Cotas de Fundos;Fundo de Investimento e de Cotas;N;;;;;;1;100;;;02.584.094/0001-19;;BOLSA DE VALORES"
    lent = (
        "Ações e outros TVM cedidos em empréstimo;Ação ordinária;N;;;;;;1;100;;;{};PJ;02.584.094/0001-19;"
        "BOLSA DE VALORES"
    )
    month = read(
        CdaExcerpt()
        .add_line("cda_fi_BLC_2", f"{FEEDER_LINE};{quota}")
        .add_line("cda_fi_BLC_8", f"{FEEDER_LINE};{lent.format('VGHF11')}")
        .add_line("cda_fi_BLC_8", f"{FEEDER_LINE};{lent.format('VISC11')}")
    )

    held = {position.asset.key for position in find(month, FEEDER_FUND).positions}
    assert asset_key.equity("VGHF11") in held
    assert declarations_of(month, asset_key.equity("VGHF11"))
    assert [declaration.asset_code for declaration in declarations_of(month, OLD_EXCHANGE)] == [None]


def test_what_a_portfolio_holds_does_not_depend_on_the_other_funds_of_the_list(read: Read) -> None:
    # The feeder owes quotas of an ETF and only gives the code. Who gives the CNPJ too is a fund that nobody follows.
    owed = "Outras operações passivas e exigibilidades;Outros;N;;;;;;1;100;;;BOVA11;;;"
    lent = (
        "Ações e outros TVM cedidos em empréstimo;Fundos de Índice;N;;;;;;1;100;;;BOVA11 - ISHARES BOVA CI - BOVA11;PJ;"
        "10.406.511/0001-61;ISHARES IBOVESPA"
    )
    month = read(
        CdaExcerpt()
        .add_line("cda_fi_BLC_8", f"{FEEDER_LINE};{owed}")
        .add_line("cda_fi_BLC_8", f"CLASSES - FIF;11.222.333/0001-81;ANOTHER FUND;2026-11-30;{lent}")
    )

    held = {position.asset.key for position in find(month, FEEDER_FUND).positions}
    assert asset_key.to_short(asset_key.fund(BOVA11)) in held


def test_equal_declarations_are_counted_by_fund(read: Read) -> None:
    month = read(CdaExcerpt())

    selic_fund = asset_key.fund(Cnpj("09215250000113"))
    assert [
        (declaration.declared_name, funds)
        for declaration, funds in month.declarations
        if declaration.asset_key == selic_fund
    ] == [("BTG PACTUAL TESOURO SELIC FUNDO DE INVESTIMENTO RENDA FIXA REFERENCIADO DI", 2)]


def test_hidden_positions_come_from_their_own_file(read: Read) -> None:
    hidden = "CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Ações;0.00;0.00;1708699.61;;2027-02-28"
    month = read(CdaExcerpt().add_line("cda_fi_CONFID", HIDDEN_FUND_HEADER).add_line("cda_fi_CONFID", hidden))

    master = check(month, MASTER_FUND)
    assert (round(master.hidden_percentage, 4), master.hidden_until) == (1, date(2027, 2, 28))


def test_an_etf_that_hides_everything_is_only_in_the_file_of_the_hidden_positions(read: Read) -> None:
    etf = (
        "CLASSES FIIM;56.176.507/0001-55;INVESTO ETF MARKETVECTOR BRAZIL TREASURY 760 DAY TARGET DURATION "
        "CLASSE DE ÍNDICE - RESP LIMITADA;2026-11-30;1400010"
    )
    month = read(
        CdaExcerpt()
        .add_line("cda_fie_CONFID", HIDDEN_ETF_HEADER)
        .add_line("cda_fie_CONFID", f"{etf};Cotas de Fundos;;;1138149;;2027-02-28")
        .add_line("cda_fie_CONFID", f"{etf};Títulos Públicos;94528116;413309460;6918267586;;2027-02-28")
        .add_line("cda_fie_CONFID", f"{etf};Valores a pagar;;;1365398;;2027-02-28"),
        "56176507000155",
    )

    (declared,) = month.portfolios
    assert (declared.fund.is_etf, declared.fund.net_asset_value) == (True, 6_918_040_337)
    portfolio = check(month, "56176507000155")
    assert (portfolio.hidden_percentage, portfolio.hidden_until) == (100, date(2027, 2, 28))
    assert portfolio.rejection_reason is None


def test_the_futures_of_an_etf_that_hides_everything_are_not_part_of_its_net_asset_value(read: Read) -> None:
    # The file does not say if it is the day's adjustment or the value of the contract.
    etf = (
        "CLASSES FIIM;68.800.108/0001-00;NU FTSE GLOBAL ALL CAP BRL HEDGE CLASSE DE ÍNDICE -  RESPONSABILIDADE "
        "LIMITADA;2026-11-30;1404398"
    )
    month = read(
        CdaExcerpt()
        .add_line("cda_fie_CONFID", HIDDEN_ETF_HEADER)
        .add_line("cda_fie_CONFID", f"{etf};Investimento no Exterior;;;108145224;;2027-02-28")
        .add_line("cda_fie_CONFID", f"{etf};Mercado Futuro - Posições vendidas;;;-741720;;2027-02-28"),
        "68800108000100",
    )

    portfolio = check(month, "68800108000100")
    assert (portfolio.net_asset_value, portfolio.hidden_percentage) == (108_145_224, 100)


def test_an_etf_that_hides_everything_is_still_an_etf_inside_a_fund(read: Read) -> None:
    name = "LETO IDEX CDI MARGEM CLASSE DE ÍNDICE -  RESPONSABILIDADE LIMITADA"
    hidden = f"CLASSES FIIM;68.910.788/0001-07;{name};2026-11-30;1400623;Debêntures;;;148076321;;2027-02-28"
    quota = f"Cotas de Fundos;Fundos de Índice;S;;;;;;150000.000000;15294000.00;;;68.910.788/0001-07;;{name}"
    month = read(
        CdaExcerpt()
        .add_line("cda_fie_CONFID", HIDDEN_ETF_HEADER)
        .add_line("cda_fie_CONFID", hidden)
        .add_line("cda_fi_BLC_2", f"{FEEDER_LINE};{quota}")
    )

    types = {position.asset.key: position.asset.type for position in find(month, FEEDER_FUND).positions}
    assert types[AssetKey("FUND|68910788000107")] is AssetType.ETF


def test_refuses_a_file_without_an_expected_column(read: Read) -> None:
    with pytest.raises(InvalidFileError, match="CD_SELIC"):
        read(CdaExcerpt().replace("CD_SELIC", "CODIGO_SELIC"))


def test_refuses_a_group_of_positions_that_it_does_not_know(read: Read) -> None:
    # With another name, what the fund owes would enter the sum as if it were an asset.
    with pytest.raises(InvalidFileError, match="Contas a pagar"):
        read(CdaExcerpt().replace(";Valores a pagar;", ";Contas a pagar;"))


def test_refuses_a_zip_without_one_of_the_files(read: Read) -> None:
    with pytest.raises(InvalidFileError, match="cda_fi_BLC_4"):
        read(CdaExcerpt().remove_file("cda_fi_BLC_4"))


def test_refuses_the_file_of_another_month(read: Read) -> None:
    with pytest.raises(InvalidFileError, match=re.escape("should have only 202610, and has 2026-11-30.")):
        read(CdaExcerpt(), period="202610")


@pytest.mark.parametrize(
    ("file", "position"),
    [
        (
            "cda_fi_BLC_4",
            "Ações;Ação ordinária;N;Para negociação;;;;;100.000000;7785.00;;;VALE3;VALE        ON      NM;"
            "BRVALEACNOR0;;",
        ),
        ("cda_fi_CONFID", "Ações;0.00;0.00;7785.00;;2027-02-28"),
    ],
)
def test_refuses_positions_of_a_fund_of_the_list_that_has_no_net_asset_value(
    read: Read, file: str, position: str
) -> None:
    # As if CVM had moved some of the funds to a file that nobody reads.
    zip_file = (
        CdaExcerpt()
        .add_line("cda_fi_CONFID", HIDDEN_FUND_HEADER)
        .add_line(file, f"CLASSES - FIF;11.222.333/0001-81;MOVED FUND;2026-11-30;{position}")
        .to_zip()
    )

    with pytest.raises(InvalidFileError, match="11222333000181"):
        read(zip_file, "11222333000181")
    assert len(read(zip_file, IVVB11).portfolios) == 1


def test_refuses_what_is_not_a_whole_zip(read: Read) -> None:
    content = CdaExcerpt().to_zip()

    for damaged in (b"<!DOCTYPE html>", content[: len(content) // 2]):
        with pytest.raises(InvalidFileError):
            read(damaged)
