"""Synthetic evidence only: no Docker, credentials, or network."""
import hashlib
import tempfile
import unittest
import zipfile
from pathlib import Path
from verify_release_bundle import verify, REPOSITORY, DESTINATION


class ReleaseBundleTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name) / "artifact.zip"
        self.approval = {"repository": REPOSITORY, "destination": DESTINATION, "source_commit": "a" * 40,
                         "image_id": "sha256:" + "b" * 64, "previous_image_id": "sha256:" + "c" * 64,
                         "run_id": 101, "run_attempt": 1, "artifact_id": 202}
        self.run = {"id": 101, "run_attempt": 1, "head_sha": "a" * 40, "event": "push",
                    "head_branch": "develop", "status": "completed", "conclusion": "success",
                    "head_repository": {"full_name": REPOSITORY}, "path": ".github/workflows/ci.yml"}
        self.artifact = {"id": 202, "expired": False, "name": "janaki-public-preview-" + "a" * 40 + "-attempt-1",
                         "workflow_run": {"id": 101, "head_sha": "a" * 40}}
        self.write_zip()

    def write_zip(self, checksum=None, extra=False, image_id=None):
        data = b"synthetic-image-archive"
        provenance = f"source_commit={'a' * 40}\nimage_id={image_id or self.approval['image_id']}\nworkflow_run=101\nworkflow_attempt=1\n"
        with zipfile.ZipFile(self.path, "w") as archive:
            archive.writestr("janaki-public-web.tar.gz", data)
            archive.writestr("SHA256SUMS", (checksum or hashlib.sha256(data).hexdigest()) + "  janaki-public-web.tar.gz\n")
            archive.writestr("provenance.txt", provenance)
            if extra:
                archive.writestr("unexpected.txt", b"no")
        self.bind_digest()

    def bind_digest(self):
        digest = "sha256:" + hashlib.sha256(self.path.read_bytes()).hexdigest()
        self.approval["artifact_digest"] = self.artifact["digest"] = digest
        self.artifact["size_in_bytes"] = self.path.stat().st_size

    def check(self):
        verify(self.path, self.approval, self.run, self.artifact)

    def test_valid(self):
        self.check()

    def test_failed_ci(self):
        self.run["conclusion"] = "failure"
        with self.assertRaisesRegex(ValueError, "CI not green"):
            self.check()

    def test_wrong_trigger(self):
        self.run["head_branch"] = "main"
        with self.assertRaisesRegex(ValueError, "wrong trigger"):
            self.check()

    def test_wrong_commit(self):
        self.run["head_sha"] = "d" * 40
        with self.assertRaisesRegex(ValueError, "wrong run commit"):
            self.check()

    def test_expired(self):
        self.artifact["expired"] = True
        with self.assertRaisesRegex(ValueError, "expired"):
            self.check()

    def test_wrong_destination(self):
        self.approval["destination"] = "production.invalid"
        with self.assertRaisesRegex(ValueError, "wrong approved destination"):
            self.check()

    def test_wrong_attempt(self):
        self.run["run_attempt"] = 2
        with self.assertRaisesRegex(ValueError, "wrong attempt"):
            self.check()

    def test_wrong_digest(self):
        self.approval["artifact_digest"] = self.artifact["digest"] = "sha256:" + "0" * 64
        with self.assertRaisesRegex(ValueError, "archive digest mismatch"):
            self.check()

    def test_wrong_image(self):
        self.write_zip(image_id="sha256:" + "d" * 64)
        with self.assertRaisesRegex(ValueError, "provenance mismatch"):
            self.check()

    def test_extra_member(self):
        self.write_zip(extra=True)
        with self.assertRaisesRegex(ValueError, "unexpected or duplicate"):
            self.check()

    def test_wrong_inner_hash(self):
        self.write_zip(checksum="0" * 64)
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            self.check()


if __name__ == "__main__":
    unittest.main()
