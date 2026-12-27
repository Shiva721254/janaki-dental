"""Synthetic integrated evidence checks; no VPS access or privileged operation."""
import io
import unittest
from dataclasses import replace
from contextlib import contextmanager
from types import SimpleNamespace
from unittest.mock import patch

import protected_handoff as handoff
from release_baseline import BaselineExpectation, BaselineObservation, MEMORY_BYTES
from release_preflight import inspect_preflight
import test_release_handoff_integration as integration


class PreflightTests(integration.HandoffFixture):
    def setUp(self):
        super().setUp()
        image = "sha256:" + "c" * 64
        digest = "d" * 64
        self.expected = BaselineExpectation(image, digest)
        self.observed = BaselineObservation(image, image, image, digest,
                                            "janaki-public-preview", "public-web",
                                            "janaki-dev.sannasoft.com", True, 0, MEMORY_BYTES)

    @contextmanager
    def opened(self, directory, name, limit):
        self.opened_names.append(name)
        data = self.files[name]
        with io.BytesIO(data) as stream:
            self.streams.append(stream)
            yield stream, SimpleNamespace(st_size=len(data))

    def preflight(self, expected, observed):
        self.opened_names, self.streams = [], []
        with patch.object(handoff, "_require_platform"), patch.object(handoff.os, "dup", return_value=42):
            with patch.object(handoff.os, "close") as close, patch.object(handoff.os, "fstat"):
                with patch.object(handoff, "_directory"), patch.object(handoff, "_unchanged"):
                    with patch.object(handoff, "_open_checked", self.opened):
                        try:
                            inspect_preflight(99, self.pins, expected, observed)
                        finally:
                            self.close_count = close.call_count

    def test_exact_approval_and_baseline_match(self):
        self.preflight(self.expected, self.observed)
        self.assertEqual(self.opened_names, ["approval.json", "run.json", "artifact.json", "release.zip"])
        self.assertTrue(all(stream.closed for stream in self.streams))
        self.assertEqual(self.close_count, 1)

    def test_independently_consistent_wrong_baseline_rejected(self):
        image = "sha256:" + "f" * 64
        expected = replace(self.expected, previous_image=image)
        observed = replace(self.observed, running_image=image, current_tag_image=image, rollback_image=image)
        with self.assertRaisesRegex(ValueError, "protected evidence rejected"):
            self.preflight(expected, observed)
        self.assertEqual(self.opened_names, ["approval.json", "run.json", "artifact.json"])
        self.assertTrue(all(stream.closed for stream in self.streams))
        self.assertEqual(self.close_count, 1)

    def test_baseline_mismatch_stops_before_handoff(self):
        observed = replace(self.observed, running_image="sha256:" + "e" * 64)
        with self.assertRaisesRegex(ValueError, "previous image identity mismatch"):
            self.preflight(self.expected, observed)
        self.assertEqual(self.opened_names, [])
        self.assertEqual(self.close_count, 0)

    def test_bad_archive_still_rejected(self):
        self.files["release.zip"] = b"x" * len(self.files["release.zip"])
        with self.assertRaisesRegex(ValueError, "protected evidence rejected"):
            self.preflight(self.expected, self.observed)
        self.assertEqual(len(self.opened_names), 4)
        self.assertTrue(all(stream.closed for stream in self.streams))


if __name__ == "__main__":
    unittest.main()
