import datetime
import tempfile
import unittest
from pathlib import Path

from check_action_runtime import parse_reference, validate_references, workflow_references

REF = "actions/checkout@" + "a" * 40
TODAY = datetime.date(2026, 12, 25)


def approved(runtime="node24"):
    return {
        "reviewed_on": "2026-12-25",
        "review_by": "2027-03-25",
        "actions": {REF: {"runtime": runtime, "version": "v5.0.0"}},
    }


class ActionRuntimeTests(unittest.TestCase):
    def test_pinned_action_is_accepted(self):
        self.assertEqual(parse_reference("  - uses: " + REF + " # v5.0.0"), REF)
        validate_references({REF}, approved(), TODAY)

    def test_unpinned_tag_is_rejected(self):
        with self.assertRaises(ValueError):
            parse_reference("  uses: actions/checkout@v4")

    def test_unknown_sha_is_rejected(self):
        with self.assertRaises(ValueError):
            validate_references({"actions/checkout@" + "b" * 40}, approved(), TODAY)

    def test_deprecated_runtime_is_rejected(self):
        with self.assertRaises(ValueError):
            validate_references({REF}, approved("node20"), TODAY)

    def test_override_flags_are_rejected(self):
        for flag in ("ACTIONS_ALLOW_USE_UNSECURE_NODE_VERSION", "FORCE_JAVASCRIPT_ACTIONS_TO_NODE24"):
            with self.subTest(flag=flag), self.assertRaises(ValueError):
                parse_reference("  " + flag + ": true")

    def test_noncanonical_uses_is_rejected(self):
        for line in ('- {uses: ' + REF + '}', "'uses': " + REF, "uses:"):
            with self.subTest(line=line), self.assertRaises(ValueError):
                parse_reference(line)

    def test_missing_and_unused_lock_entries_are_rejected(self):
        with self.assertRaises(ValueError):
            validate_references(set(), approved(), TODAY)

    def test_expired_review_is_rejected(self):
        with self.assertRaises(ValueError):
            validate_references({REF}, approved(), datetime.date(2027, 3, 26))

    def test_discovers_both_workflow_extensions(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "one.yml").write_text("uses: " + REF, encoding="utf-8")
            (root / "two.yaml").write_text("uses: actions/setup-node@" + "b" * 40, encoding="utf-8")
            self.assertEqual(len(workflow_references(root)), 2)
