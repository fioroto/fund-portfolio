"""Each folder under ``features`` is a slice: what it knows about the others is only in the types of ``shared``."""

import ast
from collections.abc import Iterator
from pathlib import Path

ROOT = Path(__file__).parents[1]
FEATURES = "fund_capture.features."

#: The only modules that know the slices, because they put them together.
COMPOSITION = {"fund_capture.pipeline", "fund_capture.settings"}

#: What reaches the network, the disk or other processes.
OUTSIDE_WORLD = (
    "concurrent",
    "fund_capture.shared.access_token",
    "fund_capture.shared.cvm_files",
    "fund_capture.shared.file_store",
    "fund_capture.shared.http_client",
    "fund_capture.shared.portfolio_api",
    "http",
    "io",
    "multiprocessing",
    "os",
    "pathlib",
    "socket",
    "subprocess",
    "tempfile",
    "urllib",
    "zipfile",
)

#: A rule may say that the content of a file makes no sense.
ALLOWED = "fund_capture.shared.cvm_files.InvalidFileError"

#: What moves data. The rules are what is left, and they are tested without any of it.
MOVES_DATA = {"handler", "cda_archive", "cda_reader", "company_files"}


def imports() -> Iterator[tuple[str, str]]:
    """Each module of the program and what it imports, as ``package.module.name``."""
    for path in sorted((ROOT / "fund_capture").rglob("*.py")):
        module = ".".join(path.relative_to(ROOT).with_suffix("").parts).removesuffix(".__init__")
        for node in ast.walk(ast.parse(path.read_text(encoding="utf-8"))):
            if isinstance(node, ast.Import):
                yield from ((module, name.name) for name in node.names)
            elif isinstance(node, ast.ImportFrom):
                assert node.level == 0, f"{module} has a relative import"
                yield from ((module, f"{node.module}.{name.name}") for name in node.names)


def slice_of(module: str) -> str:
    return module.removeprefix(FEATURES).partition(".")[0]


def test_a_slice_does_not_know_another() -> None:
    assert [
        (module, imported)
        for module, imported in imports()
        if module.startswith(FEATURES) and imported.startswith(FEATURES) and slice_of(module) != slice_of(imported)
    ] == []


def test_nothing_else_knows_the_slices() -> None:
    know_a_slice = {module for module, imported in imports() if imported.startswith(FEATURES)}

    assert {module for module in know_a_slice if not module.startswith(FEATURES)} == COMPOSITION


def test_the_rules_do_not_touch_the_network_or_the_disk() -> None:
    assert [
        (module, imported)
        for module, imported in imports()
        if module.startswith(FEATURES)
        and module.rpartition(".")[2] not in MOVES_DATA
        and f"{imported}.".startswith(tuple(f"{name}." for name in OUTSIDE_WORLD))
        and imported != ALLOWED
    ] == []


def test_every_slice_has_its_tests() -> None:
    def slices(folder: str) -> set[str]:
        return {path.name for path in (ROOT / folder / "features").iterdir() if path.is_dir() and "__" not in path.name}

    assert slices("tests") == slices("fund_capture")
