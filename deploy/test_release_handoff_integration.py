"""Read-only inspection tests; disposable synthetic files and no privileged operations."""
import hashlib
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
from release_baseline import BaselineExpectation, BaselineObservation, MEMORY_BYTES
from release_preflight import inspect_preflight

POSIX = os.name == "posix" and hasattr(os, "O_NOFOLLOW")
ROOT = POSIX and os.geteuid() == 0 and os.getegid() == 0


def pin(data):
    return hashlib.sha256(data).hexdigest()


def encode(record):
    return json.dumps(record, sort_keys=True).encode("utf-8")


class HandoffFixture(unittest.TestCase):
    def setUp(self):
        fixture = test_release_bundle.ReleaseBundleTests()
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        self.records = [encode(record) for record in (fixture.approval, fixture.run, fixture.artifact)]
        self.pins = handoff.EvidencePins(*(pin(data) for data in self.records))
        self.files = dict(zip(("approval.json", "run.json", "artifact.json"), self.records))
        self.files["release.zip"] = fixture.path.read_bytes()


class IntegratedInspectionTests(HandoffFixture):
    @contextmanager
    def opened(self, directory, name, limit):
        import io
        data = self.files[name]
        with io.BytesIO(data) as stream:
            self.streams.append(stream)
            yield stream, SimpleNamespace(st_size=len(data))

    def inspect(self):
        self.streams = []
        with patch.object(handoff.os, "fstat"), patch.object(handoff, "_directory"), patch.object(handoff, "_unchanged"):
            with patch.object(handoff, "_open_checked", self.opened):
                handoff._inspect(99, self.pins)

    def test_complete_record_and_archive_validation(self):
        self.inspect()
        self.assertEqual(len(self.streams), 4)
        self.assertTrue(all(stream.closed for stream in self.streams))

    def test_failed_pin_releases_open_stream(self):
        self.files["approval.json"] += b" "
        with self.assertRaisesRegex(ValueError, "pin mismatch"):
            self.inspect()
        self.assertEqual(len(self.streams), 1)
        self.assertTrue(all(stream.closed for stream in self.streams))

    def test_failed_archive_releases_all_streams(self):
        self.files["release.zip"] = b"x" * len(self.files["release.zip"])
        with self.assertRaisesRegex(ValueError, "digest mismatch"):
            self.inspect()
        self.assertEqual(len(self.streams), 4)
        self.assertTrue(all(stream.closed for stream in self.streams))


@unittest.skipUnless(POSIX, "Linux/POSIX kernel fixture")
class KernelInspectionTests(HandoffFixture):
    def setUp(self):
        super().setUp()
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.fd = os.open(self.root, os.O_RDONLY | os.O_DIRECTORY)
        self.addCleanup(os.close, self.fd)

    def write(self, name, data=b"synthetic"):
        path = self.root / name
        path.write_bytes(data)
        path.chmod(0o400)
        return path

    def test_descriptor_closes_after_read_with_mocked_policy(self):
        self.write("approval.json")
        with patch.object(handoff, "_file") as policy:
            with handoff._open_checked(self.fd, "approval.json", 64) as (source, info):
                opened = source.fileno()
                self.assertEqual(source.read(), b"synthetic")
                self.assertTrue(stat.S_ISREG(info.st_mode))
            policy.assert_called_once()
        with self.assertRaises(OSError):
            os.fstat(opened)

    def test_change_during_read_releases_descriptor(self):
        path = self.write("approval.json")
        with patch.object(handoff, "_file"):
            with self.assertRaisesRegex(ValueError, "evidence changed"):
                with handoff._open_checked(self.fd, "approval.json", 64) as (source, _):
                    opened = source.fileno()
                    path.chmod(0o600)
        with self.assertRaises(OSError):
            os.fstat(opened)

    def test_nonregular_fifo_rejected(self):
        os.mkfifo(self.root / "approval.json", 0o400)
        with self.assertRaisesRegex(ValueError, "unsafe evidence file"):
            with handoff._open_checked(self.fd, "approval.json", 64):
                self.fail("FIFO accepted")

    def test_missing_file_rejected(self):
        with self.assertRaises(FileNotFoundError):
            with handoff._open_checked(self.fd, "approval.json", 64):
                self.fail("missing file accepted")

    def test_hardlink_rejected(self):
        path = self.write("approval.json")
        os.link(path, self.root / "other.json")
        with self.assertRaisesRegex(ValueError, "unsafe evidence file"):
            with handoff._open_checked(self.fd, "approval.json", 64):
                self.fail("hardlinked file accepted")

    def test_wrong_mode_rejected(self):
        path = self.write("approval.json")
        path.chmod(0o600)
        with self.assertRaisesRegex(ValueError, "unsafe evidence file"):
            with handoff._open_checked(self.fd, "approval.json", 64):
                self.fail("wrong-mode file accepted")

    def test_changed_descriptor_detected(self):
        path = self.write("approval.json")
        fd = os.open(path, os.O_RDONLY)
        self.addCleanup(os.close, fd)
        before = os.fstat(fd)
        path.chmod(0o600)
        with self.assertRaisesRegex(ValueError, "evidence changed"):
            handoff._unchanged(fd, before)

    @unittest.skipIf(ROOT, "requires ordinary non-root test identity")
    def test_nonroot_cannot_inspect(self):
        with self.assertRaisesRegex(ValueError, "administrator required"):
            handoff.inspect_handoff(self.fd, self.pins)

    def prepare_root_fixture(self):
        for name, data in self.files.items():
            self.write(name, data)
        self.addCleanup(self.root.chmod, 0o700)
        self.root.chmod(0o500)

    @unittest.skipUnless(ROOT, "requires an already-root disposable test environment; no escalation")
    def test_real_root_fixture(self):
        self.prepare_root_fixture()
        handoff.inspect_handoff(self.fd, self.pins)
        self.assertTrue(stat.S_ISDIR(os.fstat(self.fd).st_mode))

    @unittest.skipUnless(ROOT, "requires an already-root disposable test environment; no escalation")
    def test_real_root_pin_mismatch(self):
        self.prepare_root_fixture()
        pins = handoff.EvidencePins("0" * 64, self.pins.run, self.pins.artifact)
        with self.assertRaisesRegex(ValueError, "protected evidence rejected"):
            handoff.inspect_handoff(self.fd, pins)
        self.assertTrue(stat.S_ISDIR(os.fstat(self.fd).st_mode))


    def baseline(self, image):
        digest = "d" * 64
        expected = BaselineExpectation(image, digest)
        observed = BaselineObservation(image, image, image, digest,
                                        "janaki-public-preview", "public-web",
                                        "janaki-dev.sannasoft.com", True, 0, MEMORY_BYTES)
        return expected, observed

    @unittest.skipUnless(ROOT, "requires an already-root disposable test environment; no escalation")
    def test_real_root_preflight_match(self):
        self.prepare_root_fixture()
        expected, observed = self.baseline("sha256:" + "c" * 64)
        inspect_preflight(self.fd, self.pins, expected, observed)
        self.assertTrue(stat.S_ISDIR(os.fstat(self.fd).st_mode))

    @unittest.skipUnless(ROOT, "requires an already-root disposable test environment; no escalation")
    def test_real_root_preflight_approval_mismatch(self):
        self.prepare_root_fixture()
        expected, observed = self.baseline("sha256:" + "f" * 64)
        with self.assertRaisesRegex(ValueError, "protected evidence rejected"):
            inspect_preflight(self.fd, self.pins, expected, observed)
        self.assertTrue(stat.S_ISDIR(os.fstat(self.fd).st_mode))


if __name__ == "__main__":
    unittest.main()
