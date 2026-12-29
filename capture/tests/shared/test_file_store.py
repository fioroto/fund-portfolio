from pathlib import Path

import pytest

from fund_capture.shared.cvm_files import InvalidFileError
from fund_capture.shared.file_store import FileStore

NAME = "month.zip"


@pytest.fixture
def store(tmp_path: Path) -> FileStore:
    return FileStore(tmp_path / "data")


def read_good(path: Path) -> bytes:
    """Refuses the content that says that it is bad."""
    content = path.read_bytes()
    if content.startswith(b"bad"):
        raise InvalidFileError("it is bad")
    return content


def test_keeps_the_newest_version_and_its_stamp(store: FileStore) -> None:
    assert store.read(NAME, read_good) == (None, None)
    assert store.find_etag(NAME) is None

    store.save(NAME, b"first", '"1"')
    assert store.find_etag(NAME) == '"1"'
    assert store.read(NAME, read_good) == (b"first", None)

    store.save(NAME, b"second", '"2"')
    assert store.find_etag(NAME) == '"2"'
    assert store.read(NAME, read_good) == (b"second", None)
    assert store.find_etag(NAME) == '"2"'


def test_a_bad_version_gives_way_to_the_one_before_it(store: FileStore) -> None:
    store.save(NAME, b"good", '"1"')
    store.read(NAME, read_good)
    store.save(NAME, b"bad", '"2"')

    assert store.read(NAME, read_good) == (b"good", "month.zip was refused: it is bad")

    # CVM is asked again, with the stamp of the version that stayed.
    assert store.find_etag(NAME) == '"1"'
    assert store.read(NAME, read_good) == (b"good", None)


def test_a_version_is_only_trusted_when_somebody_reads_it_to_the_end(store: FileStore) -> None:
    store.save(NAME, b"good", '"1"')
    store.read(NAME, read_good)
    store.save(NAME, b"bad at the end", '"2"')

    assert store.read(NAME, Path.read_bytes, to_the_end=False) == (b"bad at the end", None)
    assert store.read(NAME, read_good) == (b"good", "month.zip was refused: it is bad")


def test_a_bad_first_version_leaves_nothing(store: FileStore) -> None:
    store.save(NAME, b"bad", '"1"')

    assert store.read(NAME, read_good) == (None, "month.zip was refused: it is bad")
    assert store.find_etag(NAME) is None
    assert store.read(NAME, read_good) == (None, None)


def test_a_trusted_version_that_no_longer_reads_is_thrown_away(store: FileStore) -> None:
    """The program may change what it expects, or the disk may fail."""
    store.save(NAME, b"good", '"1"')
    store.read(NAME, read_good)
    (store.folder / NAME).write_bytes(b"bad")

    assert store.read(NAME, read_good) == (None, "month.zip was refused: it is bad")
    assert store.find_etag(NAME) is None


def test_a_version_without_a_stamp_is_asked_for_again(store: FileStore) -> None:
    store.save(NAME, b"first", '"1"')
    store.read(NAME, read_good)
    store.save(NAME, b"second", None)

    assert store.find_etag(NAME) is None
    assert store.read(NAME, read_good) == (b"second", None)
    assert store.find_etag(NAME) is None


def test_any_other_error_keeps_the_file(store: FileStore) -> None:
    store.save(NAME, b"content", '"1"')

    def fail(path: Path) -> bytes:
        raise ValueError(path)

    with pytest.raises(ValueError, match=NAME):
        store.read(NAME, fail)
    assert store.read(NAME, read_good) == (b"content", None)
