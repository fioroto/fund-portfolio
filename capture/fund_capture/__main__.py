"""``python -m fund_capture`` leaves with 0 if everything worked, 1 if something failed and 2 for wrong settings."""

import logging
import os
import sys
from argparse import ArgumentParser
from datetime import datetime, timedelta, timezone
from pathlib import Path

from fund_capture import __doc__ as description
from fund_capture.pipeline import run
from fund_capture.settings import SettingsError, load_settings
from fund_capture.shared.http_client import NoAnswerError, RefusedError

#: Without daylight saving time since 2019. Windows does not bring a time zone database.
_BRASILIA = timezone(timedelta(hours=-3))

_log = logging.getLogger("fund_capture")


def main() -> int:
    parser = ArgumentParser("fund_capture", description=description)
    parser.add_argument("--settings", type=Path, default=Path("settings.toml"), help="default: settings.toml")
    arguments = parser.parse_args()
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s", stream=sys.stdout)
    try:
        settings = load_settings(arguments.settings, os.environ)
    except SettingsError as error:
        print(error, file=sys.stderr)
        return 2

    try:
        failures = run(settings, datetime.now(_BRASILIA).date())
    except (NoAnswerError, RefusedError) as error:
        failures = [str(error)]
    for failure in failures:
        _log.error("%s", failure)
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
