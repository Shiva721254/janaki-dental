"""Synthetic-only tests. No network, private key or Docker access."""
import copy
import hashlib
import io
import os
import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock, patch

import retrieve_approved_artifact as reader


class RetrievalTests(unittest.TestCase):
    def setUp(self):
        self.run = {"id": reader.RUN, "run_attempt": 1, "head_sha": reader.COMMIT,
                    "head_branch": "develop", "head_repository": {"id": reader.REPO_ID},
                    "event": "push", "path": ".github/workflows/ci.yml",
                    "status": "completed", "conclusion": "success"}
        self.artifact = {"id": reader.ARTIFACT, "name": reader.NAME, "expired": False,
                         "size_in_bytes": reader.SIZE, "digest": "sha256:" + reader.DIGEST,
                         "workflow_run": {"id": reader.RUN, "head_sha": reader.COMMIT,
                                          "repository_id": reader.REPO_ID,
                                          "head_repository_id": reader.REPO_ID, "head_branch": "develop"}}

    def test_exact_run(self):
        reader.check_run(self.run)

    def test_failed_or_wrong_run(self):
        for field, value in [("conclusion", "failure"), ("status", "queued"), ("id", 0),
                             ("run_attempt", 2), ("head_branch", "main"), ("event", "pull_request"),
                             ("head_sha", "invalid"), ("path", "wrong.yml"), ("head_repository", {"id": 0})]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                reader.check_run(dict(self.run, **{field: value}))

    def test_exact_artifact(self):
        reader.check_artifact(self.artifact)

    def test_wrong_artifact(self):
        for field, value in [("id", 0), ("name", "wrong"), ("expired", True),
                             ("size_in_bytes", 1), ("digest", "sha256:wrong")]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                reader.check_artifact(dict(self.artifact, **{field: value}))

    def test_wrong_artifact_repository(self):
        record = copy.deepcopy(self.artifact)
        record["workflow_run"]["head_repository_id"] = 0
        with self.assertRaises(ValueError):
            reader.check_artifact(record)

    def test_exact_permissions(self):
        reader.check_permissions({"permissions": {"actions": "read", "metadata": "read"}})

    def test_broader_permissions_rejected(self):
        with self.assertRaises(ValueError):
            reader.check_permissions({"permissions": {"actions": "read", "metadata": "read", "contents": "read"}})

    def test_exact_repository_scope(self):
        reader.check_repositories({"total_count": 1, "repositories": [{"id": reader.REPO_ID, "full_name": reader.REPO}]})

    def test_broader_repository_scope(self):
        with self.assertRaises(ValueError):
            reader.check_repositories({"total_count": 2, "repositories": [{"id": reader.REPO_ID, "full_name": reader.REPO}]})

    def test_storage_url(self):
        self.assertEqual(reader.download_target("https://example.blob.core.windows.net/x?a=synthetic"),
                         ("example.blob.core.windows.net", "/x?a=synthetic"))

    def test_unsafe_storage_urls(self):
        for url in ["http://example.blob.core.windows.net/x", "https://example.org/x",
                    "https://user@example.blob.core.windows.net/x", "https://example.blob.core.windows.net:80/x",
                    "https://example.blob.core.windows.net.example.org/x", "https://example.blob.core.windows.net/x#bad"]:
            with self.subTest(url=url), self.assertRaises(ValueError):
                reader.download_target(url)

    def test_stream_integrity(self):
        payload = b"synthetic"
        output = io.BytesIO()
        reader.copy_checked(io.BytesIO(payload), output, len(payload), hashlib.sha256(payload).hexdigest())
        self.assertEqual(output.getvalue(), payload)

    def test_size_and_digest_rejections(self):
        for size, digest in [(1, "wrong"), (20, "wrong"), (9, "wrong")]:
            with self.subTest(size=size), self.assertRaises(ValueError):
                reader.copy_checked(io.BytesIO(b"synthetic"), io.BytesIO(), size, digest)

    def test_no_overwrite(self):
        payload = b"synthetic"
        with tempfile.TemporaryDirectory() as folder, patch.multiple(reader, SIZE=len(payload), DIGEST=hashlib.sha256(payload).hexdigest()):
            existing = Path(folder) / (reader.NAME + ".zip")
            existing.write_bytes(b"old")
            with self.assertRaises(ValueError):
                reader.quarantine(io.BytesIO(payload), Path(folder))
            self.assertEqual(existing.read_bytes(), b"old")

    def test_token_revoked_on_retrieval_failure(self):
        record = {"token": "synthetic-token", "permissions": {"actions": "read", "metadata": "read"}}
        with patch.object(reader, "key_path", return_value=Path("synthetic")), \
             patch.object(reader, "issue_token", return_value=record), \
             patch.object(reader, "retrieve", side_effect=ValueError("synthetic failure")), \
             patch.object(reader, "api", return_value=(204, None, b"")) as api:
            with self.assertRaises(ValueError):
                reader.main()
            api.assert_called_once_with("DELETE", "/installation/token", "synthetic-token")

    def test_storage_request_has_no_authorization_header(self):
        client = Mock()
        response = client.getresponse.return_value
        response.status = 200
        response.getheader.return_value = None
        with patch.object(reader.http.client, "HTTPSConnection", return_value=client), \
             patch.object(reader, "quarantine", return_value=Path("synthetic.zip")):
            reader.download("https://example.blob.core.windows.net/x?a=synthetic")
        client.request.assert_called_once_with("GET", "/x?a=synthetic", headers={"User-Agent": "janaki-release-reader"})

    @unittest.skipUnless(os.name == "posix", "requires Linux-compatible hard-link semantics")
    def test_atomic_publish(self):
        payload = b"synthetic"
        with tempfile.TemporaryDirectory() as folder, patch.multiple(reader, SIZE=len(payload), DIGEST=hashlib.sha256(payload).hexdigest()):
            result = reader.quarantine(io.BytesIO(payload), Path(folder))
            self.assertEqual(result.read_bytes(), payload)
            self.assertEqual(list(Path(folder).iterdir()), [result])


if __name__ == "__main__":
    unittest.main()

