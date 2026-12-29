"""The monthly zip of CVM: twelve CSV files with different columns.

Knows their layout and gives every line in the same format. A file or column that is missing refuses the whole zip.
"""

from collections.abc import Callable, Iterator, Set
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from operator import itemgetter

from fund_capture.features.import_portfolios.application import FUTURES, SWAPS, Application, parse_application, signed
from fund_capture.features.import_portfolios.records import CdaAsset, CdaLine, HiddenLine
from fund_capture.shared.cnpj import Cnpj, parse_cnpj
from fund_capture.shared.cvm_files import CvmCsv, CvmZip, InvalidFileError, Row, clean
from fund_capture.shared.model import Delivery

_ETF_CLASS = "FIIM"
_FUND_COLUMN = "CNPJ_FUNDO_CLASSE"
_CLOSED_FUNDS = "cda_fie"
_OPEN_FUNDS = "cda_fi_PL"
_QUOTAS = "cda_fi_BLC_2"
_HIDDEN_CLOSED_FUNDS = "cda_fie_CONFID"
_HIDDEN_FILES = (_HIDDEN_CLOSED_FUNDS, "cda_fi_CONFID")
_ZERO = Decimal(0)


@dataclass(frozen=True, slots=True)
class _Layout:
    """Which columns of a file hold each piece of information."""

    name: str

    #: The first column with a value gives the code.
    codes: tuple[str, ...] = ()
    description: str | None = None
    isin: str | None = None
    issuer_cnpj: str | None = None
    issuer_name: str | None = None
    start_date: str | None = None
    maturity_date: str | None = None
    country: str | None = None
    has_rates: bool = False

    #: Whether the lines of funds that nobody follows still help to describe an asset.
    describes_assets: bool = True


_LAYOUTS = (
    # ETFs, and the few FIDCs that deliver here, in a single file for every type of asset.
    _Layout(
        _CLOSED_FUNDS,
        codes=("CD_ATIVO", "CD_SELIC"),
        description="DS_ATIVO",
        issuer_cnpj="CPF_CNPJ_EMISSOR",
        issuer_name="EMISSOR",
        start_date="DT_INI_VIGENCIA",
        maturity_date="DT_VENC",
        country="PAIS",
    ),
    # The other funds, with one file for each group of assets.
    _Layout("cda_fi_BLC_1", codes=("CD_SELIC",), description="TP_TITPUB", isin="CD_ISIN", maturity_date="DT_VENC"),
    _Layout(_QUOTAS, issuer_cnpj="CNPJ_FUNDO_CLASSE_COTA", issuer_name="NM_FUNDO_CLASSE_SUBCLASSE_COTA"),
    _Layout("cda_fi_BLC_3", codes=("CD_SWAP",), description="DS_SWAP", describes_assets=False),
    _Layout(
        "cda_fi_BLC_4",
        codes=("CD_ATIVO",),
        description="DS_ATIVO",
        isin="CD_ISIN",
        start_date="DT_INI_VIGENCIA",
        maturity_date="DT_FIM_VIGENCIA",
    ),
    _Layout(
        "cda_fi_BLC_5",
        issuer_cnpj="CNPJ_EMISSOR",
        issuer_name="EMISSOR",
        maturity_date="DT_VENC",
        has_rates=True,
        describes_assets=False,
    ),
    _Layout(
        "cda_fi_BLC_6",
        issuer_cnpj="CPF_CNPJ_EMISSOR",
        issuer_name="EMISSOR",
        maturity_date="DT_VENC",
        has_rates=True,
        describes_assets=False,
    ),
    _Layout(
        "cda_fi_BLC_7", codes=("CD_ATIVO_BV_MERC",), issuer_name="EMISSOR", maturity_date="DT_VENC", country="PAIS"
    ),
    # Everything else, such as what was lent: often the only lines with both the code and the CNPJ of an ETF.
    _Layout("cda_fi_BLC_8", description="DS_ATIVO", issuer_cnpj="CPF_CNPJ_EMISSOR", issuer_name="EMISSOR"),
)


class CdaArchive:
    """The zip of one month.

    ``reference_date`` is the last day of the month, and ``funds`` has every fund that delivered, with its net asset
    value.
    """

    def __init__(self, files: CvmZip, period: str) -> None:
        """``period`` is the month that the zip must cover, as ``202611``."""
        self._files = files
        self.funds, dates = self._read_funds()
        if len(dates) != 1 or f"{min(dates):%Y%m}" != period:
            raise InvalidFileError(f"The file should have only {period}, and has {', '.join(map(str, sorted(dates)))}.")
        self.reference_date = min(dates)

    def read_lines(self, funds: Set[Cnpj]) -> Iterator[CdaLine]:
        """Every line of the given funds, and also the lines of the other funds that help to describe an asset.

        An ETF only gives the code of a share, for instance: the ISIN and the short name come from the other funds.
        """
        for layout in _LAYOUTS:
            yield from self._read_layout(layout, None if layout.describes_assets else funds)

    def read_held_funds(self) -> Iterator[tuple[Cnpj, Cnpj]]:
        """Which funds each fund invests in."""
        for layout in _LAYOUTS:
            if layout.name in (_CLOSED_FUNDS, _QUOTAS):
                for line in self._read_layout(layout, None):
                    if line.asset.application is Application.FUND_QUOTA and line.asset.issuer_cnpj:
                        yield line.fund, line.asset.issuer_cnpj

    def read_hidden_lines(self) -> Iterator[HiddenLine]:
        """What managers hide, in every fund. CVM leaves these files out when nothing is hidden any more."""
        for name in filter(self._files.has, _HIDDEN_FILES):
            csv = self._files.open_csv(name)
            fund_column = csv.column(_FUND_COLUMN)
            application_column = csv.column("TP_APLIC")
            value_column = csv.column("VL_MERC_POS_FINAL")
            date_column = csv.column("DT_CONFID_APLIC")
            for row in csv.rows():
                if fund := parse_cnpj(row[fund_column]):
                    yield HiddenLine(
                        fund,
                        parse_application(clean(row[application_column])),
                        csv.decimal(row, value_column) or _ZERO,
                        csv.date(row, date_column),
                    )

    def _read_funds(self) -> tuple[dict[Cnpj, Delivery], set[date]]:
        funds: dict[Cnpj, Delivery] = {}
        dates: set[date] = set()
        for name in (_OPEN_FUNDS, _CLOSED_FUNDS):
            csv = self._files.open_csv(name)
            type_column = csv.column("TP_FUNDO_CLASSE")
            fund_column = csv.column(_FUND_COLUMN)
            name_column = csv.column("DENOM_SOCIAL")
            date_column = csv.column("DT_COMPTC")
            value_column = csv.column("VL_PATRIM_LIQ")
            for row in csv.rows():
                cnpj = parse_cnpj(row[fund_column])
                if cnpj is None or cnpj in funds:
                    continue
                if reference_date := csv.date(row, date_column):
                    dates.add(reference_date)
                funds[cnpj] = Delivery(
                    cnpj,
                    clean(row[name_column]),
                    csv.decimal(row, value_column) or _ZERO,
                    _ETF_CLASS in row[type_column],
                )
        return funds | self._read_funds_that_hide_everything(funds.keys()), dates

    def _read_funds_that_hide_everything(self, known: Set[Cnpj]) -> dict[Cnpj, Delivery]:
        """An ETF or FIDC that hides everything is only in the file of hidden positions.

        It does not give the net asset value: what is hidden adds up to it. The other funds are always in the file of
        net asset values.
        """
        funds: dict[Cnpj, Delivery] = {}
        if not self._files.has(_HIDDEN_CLOSED_FUNDS):
            return funds
        csv = self._files.open_csv(_HIDDEN_CLOSED_FUNDS)
        type_column = csv.column("TP_FUNDO_CLASSE")
        fund_column = csv.column(_FUND_COLUMN)
        name_column = csv.column("DENOM_SOCIAL")
        application_column = csv.column("TP_APLIC")
        value_column = csv.column("VL_MERC_POS_FINAL")
        for row in csv.rows():
            cnpj = parse_cnpj(row[fund_column])
            if cnpj is None or cnpj in known:
                continue

            # Futures and swaps stay out: nothing here tells the day's adjustment from the value of the contract.
            application = parse_application(clean(row[application_column]))
            is_in_the_sum = application not in FUTURES | SWAPS
            value = signed(application, csv.decimal(row, value_column) or _ZERO) if is_in_the_sum else _ZERO
            fund = funds.get(cnpj) or Delivery(cnpj, clean(row[name_column]), _ZERO, _ETF_CLASS in row[type_column])
            funds[cnpj] = fund._replace(net_asset_value=fund.net_asset_value + value)
        return funds

    def _read_layout(self, layout: _Layout, funds: Set[Cnpj] | None) -> Iterator[CdaLine]:
        csv = self._files.open_csv(layout.name)
        fund_column = csv.column(_FUND_COLUMN)
        quantity_column = csv.column("QT_POS_FINAL")
        value_column = csv.column("VL_MERC_POS_FINAL")
        key_of, describe = _describer(csv, layout)

        # Thousands of funds hold the same assets, and describe them with the same words.
        assets: dict[tuple[str, ...], CdaAsset] = {}
        for row in csv.rows():
            fund = parse_cnpj(row[fund_column])
            if fund is None or (funds is not None and fund not in funds):
                continue
            key = key_of(row)
            asset = assets.get(key)
            if asset is None:
                asset = assets[key] = describe(row)
            yield CdaLine(fund, asset, csv.decimal(row, quantity_column), csv.decimal(row, value_column) or _ZERO)


def _describer(csv: CvmCsv, layout: _Layout) -> tuple[Callable[[Row], tuple[str, ...]], Callable[[Row], CdaAsset]]:
    """Two functions: one gives the texts of a row that describe the asset, and the other reads them."""

    def find(name: str | None) -> int | None:
        return None if name is None else csv.column(name)

    application = csv.column("TP_APLIC")
    security_type = csv.column("TP_ATIVO")
    codes = [csv.column(name) for name in layout.codes]
    description, isin = find(layout.description), find(layout.isin)
    issuer_cnpj, issuer_name = find(layout.issuer_cnpj), find(layout.issuer_name)
    start_date, maturity_date = find(layout.start_date), find(layout.maturity_date)
    country = find(layout.country)
    rates = ("CD_INDEXADOR_POSFX", "PR_INDEXADOR_POSFX", "PR_CUPOM_POSFX", "PR_TAXA_PREFX")
    index_code, index_percentage, spread, fixed_rate = (find(name if layout.has_rates else None) for name in rates)
    texts = (description, isin, issuer_cnpj, issuer_name, start_date, maturity_date, country)
    optional = (*texts, index_code, index_percentage, spread, fixed_rate)
    used = [application, security_type, *codes, *(column for column in optional if column is not None)]

    def text(row: Row, column: int | None) -> str | None:
        return None if column is None else clean(row[column]) or None

    def number(row: Row, column: int | None) -> Decimal | None:
        return None if column is None else csv.decimal(row, column)

    def day(row: Row, column: int | None) -> date | None:
        return None if column is None else csv.date(row, column)

    def describe(row: Row) -> CdaAsset:
        code = next(filter(None, (clean(row[column]) for column in codes)), None)
        return CdaAsset(
            application=parse_application(clean(row[application])),
            security_type=clean(row[security_type]),
            code=code.upper() if code else None,
            description=text(row, description),
            isin=text(row, isin),
            issuer_cnpj=parse_cnpj(text(row, issuer_cnpj)),
            issuer_name=text(row, issuer_name),
            start_date=day(row, start_date),
            maturity_date=day(row, maturity_date),
            index_code=text(row, index_code),
            index_percentage=number(row, index_percentage),
            spread=number(row, spread),
            fixed_rate=number(row, fixed_rate),
            country=text(row, country),
        )

    return itemgetter(*used), describe
