"""Read-only protected evidence inspection; never authorizes or performs deployment."""
import hashlib
import json
import os
import stat
import zipfile
from contextlib import contextmanager, ExitStack
from dataclasses import dataclass

import verify_release_bundle as bundle

JSON_LIMIT = 256 * 1024


@dataclass(frozen=True)
class EvidencePins:
    approval: str
    run: str
    artifact: str


def _require_platform():
    bundle.require(os.name == "posix" and hasattr(os, "geteuid"), "POSIX required")
    bundle.require(os.geteuid() == 0, "administrator required")
    bundle.require(os.open in os.supports_dir_fd and hasattr(os, "O_NOFOLLOW")
                   and hasattr(os, "O_NONBLOCK"), "descriptor support required")


def _directory(info):
    bundle.require(stat.S_ISDIR(info.st_mode) and info.st_uid == info.st_gid == 0
                   and stat.S_IMODE(info.st_mode) == 0o500, "unsafe handoff directory")


def _file(info, limit):
    bundle.require(stat.S_ISREG(info.st_mode) and info.st_uid == info.st_gid == 0
                   and stat.S_IMODE(info.st_mode) == 0o400 and info.st_nlink == 1,
                   "unsafe evidence file")
    bundle.require(0 < info.st_size <= limit, "evidence size rejected")


def _signature(info):
    return (info.st_dev, info.st_ino, info.st_mode, info.st_uid, info.st_gid,
            info.st_nlink, info.st_size, info.st_mtime_ns, info.st_ctime_ns)


def _unchanged(fd, before):
    bundle.require(_signature(os.fstat(fd)) == _signature(before), "evidence changed")


@contextmanager
def _open_checked(directory, name, limit):
    fd = os.open(name, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=directory)
    try:
        info = os.fstat(fd)
        _file(info, limit)
        with os.fdopen(fd, "rb", closefd=False) as source:
            yield source, info
            _unchanged(fd, info)
    finally:
        os.close(fd)


def _unique_pairs(pairs):
    result = {}
    for key, value in pairs:
        bundle.require(key not in result, "duplicate evidence key")
        result[key] = value
    return result


def _invalid_constant(value):
    raise ValueError("nonfinite JSON constant")


def _read_record(source, pin):
    bundle.require(isinstance(pin, str) and bundle.HEX.fullmatch(pin), "invalid evidence pin")
    raw = source.read(JSON_LIMIT + 1)
    bundle.require(0 < len(raw) <= JSON_LIMIT, "evidence size rejected")
    bundle.require(hashlib.sha256(raw).hexdigest() == pin, "evidence pin mismatch")
    result = json.loads(raw.decode("utf-8"), object_pairs_hook=_unique_pairs, parse_constant=_invalid_constant)
    bundle.require(isinstance(result, dict), "evidence object required")
    return result


def _records(stack, directory, pins):
    result = []
    for name, pin in (("approval.json", pins.approval), ("run.json", pins.run),
                      ("artifact.json", pins.artifact)):
        stream, _ = stack.enter_context(_open_checked(directory, name, JSON_LIMIT))
        result.append(_read_record(stream, pin))
    return result


def _inspect_archive(source, info, approval, artifact):
    bundle.require(type(artifact["size_in_bytes"]) is int and
                   info.st_size == artifact["size_in_bytes"], "archive size mismatch")
    bundle.require("sha256:" + bundle.digest(source) == approval["artifact_digest"],
                   "archive digest mismatch")
    source.seek(0)
    with zipfile.ZipFile(source) as archive:
        bundle.check_members(archive)
        bundle.check_provenance(archive, approval)
        bundle.check_image(archive)


def _exact_integers(record, keys):
    bundle.require(all(type(record[key]) is int and record[key] > 0 for key in keys),
                   "invalid evidence identifier")


def _check_records(approval, run, artifact):
    _exact_integers(run, ("id", "run_attempt"))
    _exact_integers(artifact, ("id", "size_in_bytes"))
    _exact_integers(artifact["workflow_run"], ("id",))
    bundle.check_approval(approval)
    bundle.check_run(approval, run)
    bundle.check_artifact(approval, artifact)


def _inspect_bundle(stack, directory, pins, expected_previous_image):
    approval, run, artifact = _records(stack, directory, pins)
    _check_records(approval, run, artifact)
    if expected_previous_image is not None:
        bundle.require(approval["previous_image_id"] == expected_previous_image,
                       "approval baseline mismatch")
    source, info = stack.enter_context(_open_checked(directory, "release.zip", bundle.MAX_ARCHIVE))
    _inspect_archive(source, info, approval, artifact)


def _inspect(directory, pins, expected_previous_image=None):
    before = os.fstat(directory)
    _directory(before)
    with ExitStack() as stack:
        _inspect_bundle(stack, directory, pins, expected_previous_image)
    _unchanged(directory, before)


def inspect_handoff(directory_fd, pins, *, expected_previous_image=None):
    """External trusted caller supplies directory and independently authenticated evidence pins."""
    _require_platform()
    directory = os.dup(directory_fd)
    try:
        _inspect(directory, pins, expected_previous_image)
    except (ValueError, KeyError, TypeError, AttributeError, OSError, RuntimeError, OverflowError, zipfile.BadZipFile):
        raise ValueError("protected evidence rejected") from None
    finally:
        os.close(directory)
