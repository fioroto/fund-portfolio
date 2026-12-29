"""The files of CVM kept on this machine."""

from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path
from typing import TypeVar

from fund_capture.shared.cvm_files import InvalidFileError

_T = TypeVar("_T")


@dataclass(frozen=True, slots=True)
class FileStore:
    """The last version of each file that could be read, and the one that has just arrived.

    A new version waits in a folder of its own until somebody reads it to the end. If it is not what CVM publishes, it
    is thrown away and the version before stays, so that no portfolio or name is lost. CVM is asked for it again in the
    next run.
    """

    folder: Path

    def find_etag(self, name: str) -> str | None:
        """The stamp that CVM gave to the newest version here."""
        path = next((path for path in self._versions(name) if path.exists()), None)
        stamp = path and _stamp(path)
        return stamp.read_text("ascii") if stamp and stamp.exists() else None

    def save(self, name: str, content: bytes, etag: str | None) -> None:
        new, _ = self._versions(name)
        new.parent.mkdir(parents=True, exist_ok=True)
        incomplete = new.with_name(f"{name}.part")
        incomplete.write_bytes(content)
        if etag:
            _stamp(incomplete).write_text(etag, "ascii")
        _move(incomplete, new)

    def read(self, name: str, reader: Callable[[Path], _T], *, to_the_end: bool = True) -> tuple[_T | None, str | None]:
        """What ``reader`` finds in the newest good version, and why a version was refused, if one was.

        ``reader`` raises InvalidFileError to refuse a version. When it does not read ``to_the_end``, a new version is
        still not trusted.
        """
        failure = None
        new, trusted = self._versions(name)
        for path in filter(Path.exists, (new, trusted)):
            try:
                result = reader(path)
            except InvalidFileError as error:
                failure = failure or f"{name} was refused: {error}"
                _delete(path)
                continue
            if path == new and to_the_end:
                _move(new, trusted)
            return result, failure
        return None, failure

    def _versions(self, name: str) -> tuple[Path, Path]:
        return self.folder / "new" / name, self.folder / name


def _stamp(path: Path) -> Path:
    return path.with_name(f"{path.name}.etag")


def _move(source: Path, target: Path) -> None:
    """The stamp leaves first and arrives last: if the program stops in between, the file is downloaded again."""
    _stamp(target).unlink(missing_ok=True)
    source.replace(target)
    if _stamp(source).exists():
        _stamp(source).replace(_stamp(target))


def _delete(path: Path) -> None:
    _stamp(path).unlink(missing_ok=True)
    path.unlink()
