"""What the API takes and gives, from docs/openapi.json. The tests of the API check that the document is true."""

import json
from functools import cache
from pathlib import Path
from typing import Any

from jsonschema import Draft202012Validator, FormatChecker

_DOCUMENT = Path(__file__).parents[3] / "docs" / "openapi.json"


@cache
def _read_components() -> dict[str, Any]:
    components: dict[str, Any] = json.loads(_DOCUMENT.read_text("utf-8"))["components"]
    return components


@cache
def _create_validator(schema: str) -> Draft202012Validator:
    return Draft202012Validator(
        {"$ref": f"#/components/schemas/{schema}", "components": _read_components()}, format_checker=FormatChecker()
    )


def find_error(schema: str, content: object) -> str | None:
    """Why the API would not take this, or None."""
    error = next(_create_validator(schema).iter_errors(content), None)
    return f"{error.json_path}: {error.message}" if error else None


def read_words(schema: str) -> set[str]:
    """The words that a field may have."""
    return {word for word in _read_components()["schemas"][schema]["enum"] if word}
