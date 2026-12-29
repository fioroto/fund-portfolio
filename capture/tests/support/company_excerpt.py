"""Real excerpts of the files about the companies behind the assets of the portfolios."""

import io
import zipfile
from pathlib import Path

_FOLDER = Path(__file__).parents[1] / "excerpts"


def register() -> bytes:
    """The list of public companies, ``cad_cia_aberta.csv``."""
    return (_FOLDER / "cad_cia_aberta.csv").read_bytes()


def registration_forms(old: str = "", new: str = "") -> bytes:
    """``fca_cia_aberta_2026.zip``, with one text in the place of another."""
    return _zip("fca_cia_aberta_2026", old, new)


def reference_forms(old: str = "", new: str = "") -> bytes:
    """``fre_cia_aberta_2026.zip``, with one text in the place of another."""
    return _zip("fre_cia_aberta_2026", old, new)


def _zip(folder: str, old: str, new: str) -> bytes:
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, "w") as archive:
        for path in sorted((_FOLDER / folder).iterdir()):
            content = path.read_bytes().decode("latin-1")
            archive.writestr(path.name, (content.replace(old, new) if old else content).encode("latin-1"))
    return stream.getvalue()
