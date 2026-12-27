"""Disposable tests for read-only protected evidence checks."""
import hashlib
import io
import json
import os
import stat
import tempfile
import unittest
from contextlib import contextmanager
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import protected_handoff as handoff
import test_release_bundle


def metadata(mode, uid=0, gid=0, nlink=1, size=1):
    return SimpleNamespace(st_mode=mode, st_uid=uid, st_gid=gid, st_nlink=nlink, st_size=size)


def pin(raw):
    return hashlib.sha256(raw).hexdigest()


class ProtectedHandoffTests(unittest.TestCase):
    def test_directory_policy(self):
        handoff._directory(metadata(stat.S_IFDIR | 0o500))
        for info in (metadata(stat.S_IFDIR | 0o700), metadata(stat.S_IFDIR | 0o500, uid=1),
                     metadata(stat.S_IFDIR | 0o500, gid=1), metadata(stat.S_IFREG | 0o500)):
            with self.assertRaises(ValueError):
                handoff._directory(info)

    def test_file_policy(self):
        handoff._file(metadata(stat.S_IFREG | 0o400), 10)
        for info in (metadata(stat.S_IFREG | 0o600), metadata(stat.S_IFREG | 0o400, uid=1),
                     metadata(stat.S_IFREG | 0o400, gid=1), metadata(stat.S_IFREG | 0o400, nlink=2),
                     metadata(stat.S_IFIFO | 0o400), metadata(stat.S_IFLNK | 0o400),
                     metadata(stat.S_IFREG | 0o400, size=0), metadata(stat.S_IFREG | 0o400, size=11)):
            with self.assertRaises(ValueError):
                handoff._file(info, 10)

    def test_pinned_json(self):
        raw = b'{"ok":true}'
        self.assertEqual(handoff._read_record(io.BytesIO(raw), pin(raw)), {"ok": True})
        with self.assertRaises(ValueError):
            handoff._read_record(io.BytesIO(raw), "0" * 64)

    def test_invalid_json(self):
        for raw in (b'{"n":1,"n":2}', b'[]', b'{"n":NaN}', b'\xff', b' ', b'x' * (handoff.JSON_LIMIT + 1)):
            with self.assertRaises(ValueError):
                handoff._read_record(io.BytesIO(raw), pin(raw))

    def test_unsupported_platform(self):
        with patch.object(handoff.os, "name", "nt"):
            with self.assertRaisesRegex(ValueError, "POSIX required"):
                handoff._require_platform()

    def test_non_root(self):
        with patch.object(handoff.os, "name", "posix"), patch.object(handoff.os, "geteuid", create=True, return_value=1000):
            with self.assertRaisesRegex(ValueError, "administrator required"):
                handoff._require_platform()

    def fixture(self):
        fixture = test_release_bundle.ReleaseBundleTests()
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        return fixture

    def test_metadata_identifiers_reject_coercion(self):
        fixture = self.fixture()
        handoff._check_records(fixture.approval, fixture.run, fixture.artifact)
        for value in (101.0, True, "101"):
            fixture.run["id"] = value
            with self.assertRaises(ValueError):
                handoff._check_records(fixture.approval, fixture.run, fixture.artifact)

    def test_same_stream_archive(self):
        fixture = self.fixture()
        raw = fixture.path.read_bytes()
        handoff._inspect_archive(io.BytesIO(raw), metadata(0, size=len(raw)), fixture.approval, fixture.artifact)
        with self.assertRaisesRegex(ValueError, "archive digest"):
            handoff._inspect_archive(io.BytesIO(b'x' * len(raw)), metadata(0, size=len(raw)), fixture.approval, fixture.artifact)

    def test_inner_digest_rejected(self):
        fixture = self.fixture()
        fixture.write_zip(checksum="0" * 64)
        raw = fixture.path.read_bytes()
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            handoff._inspect_archive(io.BytesIO(raw), metadata(0, size=len(raw)), fixture.approval, fixture.artifact)

    def test_records_fixed_names_and_pins(self):
        from contextlib import ExitStack
        raw = json.dumps({"synthetic": True}).encode()
        names = []
        @contextmanager
        def opened(directory, name, limit):
            names.append(name)
            yield io.BytesIO(raw), None
        with patch.object(handoff, "_open_checked", opened), ExitStack() as stack:
            self.assertEqual(handoff._records(stack, 12, handoff.EvidencePins(*([pin(raw)] * 3))), [{"synthetic": True}] * 3)
        self.assertEqual(names, ["approval.json", "run.json", "artifact.json"])

    def test_entrypoint_closes_duplicate_on_outcomes(self):
        for failure in (None, ValueError("invalid")):
            with patch.object(handoff, "_require_platform"), patch.object(handoff.os, "dup", return_value=42), patch.object(handoff.os, "close") as close:
                with patch.object(handoff, "_inspect", side_effect=failure):
                    if failure:
                        with self.assertRaisesRegex(ValueError, "protected evidence rejected"):
                            handoff.inspect_handoff(10, None)
                    else:
                        handoff.inspect_handoff(10, None)
                close.assert_called_once_with(42)

    @unittest.skipUnless(os.name == "posix" and hasattr(os, "O_NOFOLLOW"), "POSIX kernel fixture")
    def test_symlink_rejected_by_open(self):
        with tempfile.TemporaryDirectory() as directory:
            Path(directory, "target").write_bytes(b"fixture")
            Path(directory, "approval.json").symlink_to("target")
            fd = os.open(directory, os.O_RDONLY)
            try:
                with self.assertRaises(OSError), handoff._open_checked(fd, "approval.json", 10):
                    self.fail("symlink accepted")
            finally:
                os.close(fd)


if __name__ == "__main__":
    unittest.main()
