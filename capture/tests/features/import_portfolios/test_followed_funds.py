from decimal import Decimal

from fund_capture.features.import_portfolios.followed_funds import find_followed_funds
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Delivery

FEEDER = Cnpj("13143665000104")
MASTER = Cnpj("20485420000112")
CASH = Cnpj("09215250000113")
ETF = Cnpj("10406511000161")
REAL_ESTATE_FUND = Cnpj("25382606000160")
STRANGER = Cnpj("59172415000195")

DELIVERED = {
    cnpj: Delivery(cnpj, "FUND", Decimal(1), is_etf=cnpj == ETF) for cnpj in (FEEDER, MASTER, CASH, ETF, STRANGER)
}


def test_follows_the_funds_inside_the_funds_of_the_list() -> None:
    held_funds = [(FEEDER, MASTER), (MASTER, CASH), (STRANGER, ETF)]

    assert find_followed_funds([FEEDER], DELIVERED, held_funds) == [FEEDER, MASTER, CASH]


def test_an_etf_is_only_followed_when_it_is_on_the_list() -> None:
    assert find_followed_funds([FEEDER], DELIVERED, [(FEEDER, ETF)]) == [FEEDER]
    assert find_followed_funds([ETF], DELIVERED, []) == [ETF]


def test_ignores_funds_that_did_not_deliver_and_funds_that_hold_each_other() -> None:
    held_funds = [(FEEDER, MASTER), (MASTER, FEEDER), (FEEDER, REAL_ESTATE_FUND)]

    assert find_followed_funds([FEEDER, REAL_ESTATE_FUND], DELIVERED, held_funds) == [FEEDER, MASTER]
