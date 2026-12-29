"""The parts of the program, in order. Only this file knows them all."""

from concurrent.futures import ProcessPoolExecutor
from datetime import date
from multiprocessing import get_context

from fund_capture.features.download_source_files.handler import download_source_files
from fund_capture.features.expand_portfolios.handler import expand_portfolios
from fund_capture.features.import_portfolios.handler import import_portfolios
from fund_capture.features.match_issuers.handler import match_issuers
from fund_capture.features.name_assets.handler import name_assets
from fund_capture.features.release_portfolios.handler import release_portfolios
from fund_capture.features.send_portfolios.handler import send_portfolios
from fund_capture.settings import Settings
from fund_capture.shared.access_token import AccessToken
from fund_capture.shared.file_store import FileStore
from fund_capture.shared.http_client import HttpClient
from fund_capture.shared.portfolio_api import PortfolioApi


def run(settings: Settings, today: date) -> list[str]:
    """Returns what went wrong. The parts that follow a failure work with what is already on this machine."""
    http = HttpClient()
    store = FileStore(settings.folder)
    access = settings.access
    api = PortfolioApi(
        http, settings.api_address, (lambda: access) if isinstance(access, str) else AccessToken(http, access).get
    )

    fund_list = api.read_funds()
    if not fund_list:
        # Without this, a wrong table or a failed load of the list would look like a day without news, forever.
        return ["The list of funds is empty."]

    failures = download_source_files(http, settings.cvm_address, store, today)
    with ProcessPoolExecutor(settings.processes, get_context("spawn")) as executor:
        imported = import_portfolios(store, today, fund_list, settings.import_limits, executor)
    issuers, refused_files = match_issuers(store, today, imported.months)
    assets = name_assets(imported.months, issuers, fund_list)
    expanded = expand_portfolios(imported.months, imported.deliveries, assets, fund_list, settings.expansion_limits)
    records = release_portfolios(imported.months, expanded, imported.deliveries, fund_list, settings.release_limits)
    return [
        *failures,
        *imported.failures,
        *refused_files,
        *send_portfolios(api, records, assets, settings.send_limits),
    ]
