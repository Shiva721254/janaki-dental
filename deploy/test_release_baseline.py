"""Synthetic comparison tests; no Docker, real release IDs, credentials or network."""
import unittest
from dataclasses import replace
from release_baseline import BaselineExpectation, BaselineObservation, compare_baseline, MEMORY_BYTES

IMAGE = "sha256:" + "a" * 64
OTHER_IMAGE = "sha256:" + "b" * 64
DIGEST = "c" * 64


class BaselineComparisonTests(unittest.TestCase):
    def setUp(self):
        self.expected = BaselineExpectation(IMAGE, DIGEST)
        self.observed = BaselineObservation(IMAGE, IMAGE, IMAGE, DIGEST,
                                            "janaki-public-preview", "public-web",
                                            "janaki-dev.sannasoft.com", True, 0, MEMORY_BYTES)

    def rejected(self, field, value, reason):
        with self.assertRaisesRegex(ValueError, reason):
            compare_baseline(self.expected, replace(self.observed, **{field: value}))

    def test_exact_baseline(self):
        self.assertIsNone(compare_baseline(self.expected, self.observed))

    def test_three_image_identities_required(self):
        for field in ("running_image", "current_tag_image", "rollback_image"):
            with self.subTest(field=field):
                self.rejected(field, OTHER_IMAGE, "image identity mismatch")

    def test_missing_rollback_identity(self):
        self.rejected("rollback_image", None, "image identity mismatch")

    def test_compose_mismatch(self):
        self.rejected("compose_sha256", "d" * 64, "Compose digest mismatch")

    def test_scope_mismatch(self):
        for field in ("project", "service", "destination"):
            with self.subTest(field=field):
                self.rejected(field, "other", "wrong")

    def test_stopped_or_nonboolean_running(self):
        for value in (False, 1, None):
            self.rejected("running", value, "not running")

    def test_no_published_ports(self):
        for value in (1, -1, False, 0.0, None):
            self.rejected("published_port_count", value, "published ports")

    def test_memory_limit(self):
        for value in (0, MEMORY_BYTES + 1, float(MEMORY_BYTES), None):
            self.rejected("memory_bytes", value, "memory limit")

    def test_invalid_expected_pins(self):
        for field in ("previous_image", "compose_sha256"):
            with self.assertRaisesRegex(ValueError, "invalid"):
                compare_baseline(replace(self.expected, **{field: "bad"}), self.observed)

    def test_untyped_input_rejected(self):
        with self.assertRaisesRegex(ValueError, "invalid baseline expectation"):
            compare_baseline({}, self.observed)
        with self.assertRaisesRegex(ValueError, "invalid baseline observation"):
            compare_baseline(self.expected, {})


if __name__ == "__main__":
    unittest.main()
