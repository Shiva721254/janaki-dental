"""Synthetic gate tests; never invoke container or root environment inspection."""
import unittest
from run_root_fixture_ci import _require_complete_result, ROOT_TEST_NAMES


def result(count):
    value = unittest.TestResult()
    value.testsRun = count
    return value


class RootFixtureRunnerTests(unittest.TestCase):
    def test_exact_unskipped_success(self):
        _require_complete_result(result(len(ROOT_TEST_NAMES)))

    def test_missing_case_rejected(self):
        with self.assertRaises(SystemExit):
            _require_complete_result(result(len(ROOT_TEST_NAMES) - 1))

    def test_skipped_case_rejected(self):
        value = result(len(ROOT_TEST_NAMES))
        value.skipped.append((None, "synthetic skip"))
        with self.assertRaises(SystemExit):
            _require_complete_result(value)

    def test_failed_case_rejected(self):
        value = result(len(ROOT_TEST_NAMES))
        value.failures.append((None, "synthetic failure"))
        with self.assertRaises(SystemExit):
            _require_complete_result(value)


if __name__ == "__main__":
    unittest.main()
