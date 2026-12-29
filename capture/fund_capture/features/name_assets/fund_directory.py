"""Finds the fund behind a quota, by CNPJ or by the code on the exchange."""

import re
from collections import Counter
from collections.abc import Iterable, Mapping
from typing import NamedTuple

from fund_capture.features.name_assets.company_directory import ISSUER_CODE_LENGTH
from fund_capture.features.name_assets.declarations import Declarations, Statement
from fund_capture.features.name_assets.fund_name import without_legal_part
from fund_capture.shared import asset_key
from fund_capture.shared.asset_key import AssetKey
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType

_QUOTA_CODE = re.compile(r".{4}11")
_KINDS = (
    ("Fiagro", re.compile(r"\bFIAGRO\b|CADEIAS PRODUTIVAS|CADEIAS DO AGRO", re.IGNORECASE)),
    ("FIDC", re.compile(r"\b(?:FIC-?)?FIDCS?\b|DIREITOS CREDIT", re.IGNORECASE)),
    ("FII", re.compile(r"\bFIIS?\b|\bIMOB", re.IGNORECASE)),
    ("FIP", re.compile(r"\bFIPS?\b|PARTICIPA[CÇ][OÕ]ES", re.IGNORECASE)),
)


class KnownFund(NamedTuple):
    """A fund of the list, or one that delivers its portfolio at CVM. The name in the list wins over the one at CVM."""

    cnpj: Cnpj
    ticker: str | None = None
    listed_name: str | None = None
    cvm_name: str | None = None
    is_etf: bool | None = None


class Fund(NamedTuple):
    """A fund as the screen shows it. The kind is "ETF", "FII", "FIDC" and so on."""

    cnpj: Cnpj
    type: AssetType
    name: str
    kind: str
    ticker: str | None


class FundDirectory:
    def __init__(
        self,
        known_funds: Iterable[KnownFund],
        assets: Mapping[AssetKey, Declarations],
        statements: Iterable[Statement],
    ) -> None:
        known = {fund.cnpj: fund for fund in known_funds}
        declared = {cnpj: said for key, said in assets.items() if (cnpj := asset_key.held_fund(key))}
        tickers = _find_tickers(known.values(), statements)
        self._funds = {
            cnpj: _describe(known.get(cnpj) or KnownFund(cnpj), declared.get(cnpj) or Declarations(), tickers.get(cnpj))
            for cnpj in known.keys() | declared.keys()
        }
        self._funds_by_issuer_code = {
            ticker[:ISSUER_CODE_LENGTH]: self._funds[cnpj] for cnpj, ticker in tickers.items()
        }

    def find_by_cnpj(self, cnpj: Cnpj) -> Fund | None:
        return self._funds.get(cnpj)

    def find_by_ticker(self, ticker: str) -> Fund | None:
        """The fund that trades as BOVA11, or whose new quotas trade as HGLG13."""
        return self._funds_by_issuer_code.get(ticker[:ISSUER_CODE_LENGTH])


def _find_tickers(known_funds: Iterable[KnownFund], statements: Iterable[Statement]) -> dict[Cnpj, str]:
    """The ticker in the list, or else the one that the funds write next to the CNPJ.

    A manager may write it next to the wrong fund, so each ticker stays with the fund that has more votes.
    """
    votes: Counter[tuple[Cnpj, str]] = Counter()
    for declared, _, fund_count in statements:
        cnpj = asset_key.held_fund(declared.asset_key)
        if cnpj and declared.asset_code and _QUOTA_CODE.fullmatch(declared.asset_code):
            votes[cnpj, declared.asset_code] += fund_count
    listed = sorted((fund.cnpj, fund.ticker) for fund in known_funds if fund.ticker)
    written = sorted(votes, key=lambda item: (-votes[item], item))

    owners: dict[str, tuple[Cnpj, str]] = {}
    for cnpj, ticker in [*listed, *written]:
        if len(ticker) > ISSUER_CODE_LENGTH:
            owners.setdefault(ticker[:ISSUER_CODE_LENGTH], (cnpj, ticker))
    tickers: dict[Cnpj, str] = {}
    for cnpj, ticker in owners.values():
        tickers.setdefault(cnpj, ticker)
    return tickers


def _describe(known: KnownFund, said: Declarations, ticker: str | None) -> Fund:
    cvm_name = known.cvm_name or said.latest(lambda declared: declared.declared_name)
    is_etf = said.type is AssetType.ETF if known.is_etf is None else known.is_etf
    return Fund(
        known.cnpj,
        AssetType.ETF if is_etf else AssetType.FUND,
        known.listed_name or (without_legal_part(cvm_name) if cvm_name else known.cnpj),
        "ETF" if is_etf else _find_kind(cvm_name or known.listed_name or ""),
        ticker,
    )


def _find_kind(name: str) -> str:
    return next((kind for kind, pattern in _KINDS if pattern.search(name)), "fundo")
