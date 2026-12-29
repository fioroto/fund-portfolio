"""Finds the company behind an asset. A company has one name, in its shares, debentures and deposits."""

from collections import Counter, defaultdict
from collections.abc import Iterable, Mapping, Sequence
from functools import lru_cache
from typing import NamedTuple

from fund_capture.features.name_assets import company_name, issuer_name
from fund_capture.features.name_assets.declarations import Declarations, Statement
from fund_capture.shared.cnpj import Cnpj
from fund_capture.shared.model import AssetType, Declaration, Issuer

ISSUER_CODE_LENGTH = 4

#: A text shorter than this may be the start of many names.
_SHORTEST_CUT_NAME = 10
_SHARES = frozenset({AssetType.STOCK, AssetType.UNIT})


class Company(NamedTuple):
    """A company as the screen shows it."""

    name: str
    sector: str | None = None


class CompanyDirectory:
    def __init__(
        self, issuers: Iterable[Issuer], assets: Iterable[Declarations], statements: Sequence[Statement]
    ) -> None:
        issuers = sorted(issuers)
        self._declared_codes = {issuer.issuer_code: issuer.cnpj for issuer in issuers if issuer.is_declared}
        self._matched_codes = {issuer.issuer_code: issuer.cnpj for issuer in issuers if not issuer.is_declared}
        short_names = self._find_short_names(assets)
        self._companies: dict[Cnpj, Company] = {}
        for issuer in issuers:
            if issuer.cnpj not in self._companies:
                self._companies[issuer.cnpj] = _describe(issuer, short_names.get(issuer.cnpj, ()))
        self._other_issuers = self._name_other_issuers(statements)
        self._full_names = _index_full_names(issuers)
        self._short_names = self._index_short_names(statements)
        self.find_by_name = lru_cache(maxsize=None)(self._find_by_name)

    def find_by_code(self, asset_code: str, isin: str | None = None) -> Company | None:
        """The company that declared the code.

        When nobody did, the letters in the middle of the ISIN tell: they stay the same when a company changes the code
        of its shares.
        """
        cnpj = self._find_cnpj(asset_code, isin)
        return self._companies[cnpj] if cnpj else None

    def find_by_cnpj(self, cnpj: Cnpj | None) -> Company | None:
        """A company with shares or debentures."""
        return self._companies.get(cnpj) if cnpj else None

    def find_issuer(self, said: Declarations) -> Company | None:
        """Whoever issued a deposit or a credit: also the banks and firms that are not public companies."""
        cnpj = said.most_common(lambda declared: declared.issuer_cnpj)
        if company := self.find_by_cnpj(cnpj) or (self._other_issuers.get(cnpj) if cnpj else None):
            return company
        if company := self.find_by_name(said.most_common(lambda declared: declared.issuer_name)):
            return company
        name = issuer_name.choose(said)
        return Company(name) if name else None

    def _find_by_name(self, text: str | None) -> Company | None:
        """The company with shares or debentures that a text names.

        By its short name on the exchange ("AXIA ENERGIA ON NM"), or by its legal or trade name, even when the text
        stops before the end ("HAPVIDA PARTICIPACOES E INVESTIMENT").
        """
        if text is None:
            return None
        short_name = company_name.from_share_name(text) or text
        key = company_name.to_key(text)
        cnpj = self._short_names.get(company_name.to_key(short_name)) or self._full_names.get(key)
        if cnpj is None and len(key) >= _SHORTEST_CUT_NAME:
            candidates = {cnpj for name, cnpj in self._full_names.items() if name.startswith(key)}
            cnpj = candidates.pop() if len(candidates) == 1 else None
        return self._companies[cnpj] if cnpj else None

    def _find_cnpj(self, asset_code: str, isin: str | None) -> Cnpj | None:
        issuer_code = asset_code[:ISSUER_CODE_LENGTH]
        isin_code = isin[2 : ISSUER_CODE_LENGTH + 2] if isin and len(isin) > ISSUER_CODE_LENGTH + 2 else ""
        return (
            self._declared_codes.get(issuer_code)
            or self._declared_codes.get(isin_code)
            or self._matched_codes.get(issuer_code)
        )

    def _find_short_names(self, assets: Iterable[Declarations]) -> dict[Cnpj, Sequence[str]]:
        """The short names of each company, taken from its share that more funds hold today."""
        best: dict[Cnpj, tuple[int, int, Sequence[str]]] = {}
        for said in assets:
            code = said.most_common(lambda declared: declared.asset_code) if said.type in _SHARES else None
            if code is None:
                continue
            cnpj = self._find_cnpj(code, said.most_common(lambda declared: declared.isin))
            short_names = find_short_names(said)
            if cnpj and short_names:
                rank = (said.last_reference_date.toordinal(), said.fund_count)
                if cnpj not in best or rank > best[cnpj][:2]:
                    best[cnpj] = (*rank, short_names)
        return {cnpj: short_names for cnpj, (_, _, short_names) in best.items()}

    def _name_other_issuers(self, statements: Iterable[Statement]) -> dict[Cnpj, Company]:
        """The banks and firms that are not public companies, by what the funds call them."""
        said_of: defaultdict[Cnpj, list[Statement]] = defaultdict(list)
        for statement in statements:
            declared = statement.declared
            if (
                declared.issuer_cnpj
                and declared.issuer_name
                and declared.asset_type not in _SHARES
                and declared.issuer_cnpj not in self._companies
            ):
                said_of[declared.issuer_cnpj].append(statement)
        names = {cnpj: issuer_name.choose(Declarations(said)) for cnpj, said in said_of.items()}
        return {cnpj: Company(name) for cnpj, name in names.items() if name}

    def _index_short_names(self, statements: Iterable[Statement]) -> dict[str, Cnpj]:
        """All the short names that the shares of each company had in the period."""
        votes: defaultdict[str, Counter[Cnpj]] = defaultdict(Counter)
        for declared, _, fund_count in statements:
            if declared.asset_type not in _SHARES or not declared.asset_code:
                continue
            name = _short_name(declared)
            cnpj = self._find_cnpj(declared.asset_code, declared.isin) if name else None
            if name and cnpj:
                votes[company_name.to_key(name)][cnpj] += fund_count
        return {name: min(owners, key=lambda cnpj: (-owners[cnpj], cnpj)) for name, owners in votes.items()}


def find_short_names(said: Declarations) -> list[str]:
    """What the exchange calls the share, without the class and the tier of the market."""
    return said.latest_with_rivals(_short_name)


def _short_name(declared: Declaration) -> str | None:
    return company_name.from_share_name(declared.declared_name) if declared.isin and declared.declared_name else None


def _describe(issuer: Issuer, short_names: Sequence[str]) -> Company:
    name = company_name.choose(issuer.trade_name, issuer.legal_name, short_names)
    return Company(name or issuer.issuer_code, issuer.sector)


def _index_full_names(issuers: Iterable[Issuer]) -> Mapping[str, Cnpj]:
    """The legal and trade names.

    Two companies of the same group may share a trade name, which then tells nothing.
    """
    owners: defaultdict[str, set[Cnpj]] = defaultdict(set)
    for issuer in issuers:
        for name in filter(None, (issuer.legal_name, issuer.trade_name)):
            owners[company_name.to_key(name)].add(issuer.cnpj)
    return {name: cnpjs.pop() for name, cnpjs in owners.items() if name and len(cnpjs) == 1}
