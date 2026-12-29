"""Chooses whose portfolios are read."""

from collections import defaultdict
from collections.abc import Iterable, Mapping

from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import Delivery


def find_followed_funds(
    fund_list: Iterable[Cnpj], delivered: Mapping[Cnpj, Delivery], held_funds: Iterable[tuple[Cnpj, Cnpj]]
) -> list[Cnpj]:
    """The funds of the list and, level after level, the funds they invest in.

    An ETF inside a fund is shown as a single line, so it is only followed when it is on the list itself.
    """
    held_by: defaultdict[Cnpj, list[Cnpj]] = defaultdict(list)
    for fund, held in held_funds:
        held_by[fund].append(held)

    # The dictionary grows while it is read: it is the queue, and also what was already seen.
    followed = dict.fromkeys(cnpj for cnpj in fund_list if cnpj in delivered)
    pending = list(followed)
    while pending:
        for held in held_by.get(pending.pop(), ()):
            held_fund = delivered.get(held)
            if held_fund and not held_fund.is_etf and held not in followed:
                followed[held] = None
                pending.append(held)
    return list(followed)
