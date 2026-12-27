"""Synthetic local tests for the CI-only rehearsal guard and restoration flow."""
import unittest
from unittest.mock import patch, call
import rehearse_fixture_rollback as drill


class FixtureRehearsalTests(unittest.TestCase):
    def fixture(self):
        with patch.object(drill, "image_identity", side_effect=["sha256:" + "a" * 64, "sha256:" + "b" * 64]):
            return drill.Rehearsal("1-1")

    def test_refuse_non_hosted_runner(self):
        with patch.dict(drill.os.environ, {}, clear=True):
            with self.assertRaisesRegex(RuntimeError, "hosted CI only"):
                drill.ci_suffix()

    def test_validate_suffix(self):
        env = {"GITHUB_ACTIONS": "true", "RUNNER_ENVIRONMENT": "github-hosted",
               "GITHUB_RUN_ID": "123", "GITHUB_RUN_ATTEMPT": "1"}
        with patch.dict(drill.os.environ, env, clear=True):
            self.assertEqual(drill.ci_suffix(), "123-1")
            with patch.dict(drill.os.environ, {"GITHUB_RUN_ID": "bad"}):
                with self.assertRaisesRegex(RuntimeError, "invalid hosted"):
                    drill.ci_suffix()

    def test_distinct_image_identity_required(self):
        with patch.object(drill, "image_identity", return_value="sha256:" + "a" * 64):
            with self.assertRaisesRegex(RuntimeError, "identities must differ"):
                drill.Rehearsal("1-1")

    def test_failure_does_not_count_as_expected_503(self):
        fixture = self.fixture()
        with patch.object(fixture, "replace") as replace, patch.object(fixture, "restore") as restore:
            with patch.object(fixture, "observed", return_value=False):
                with self.assertRaisesRegex(RuntimeError, "injected 503 not observed"):
                    fixture.failure_rehearsal()
            replace.assert_called_once_with(fixture.candidate, failed=True)
            restore.assert_called_once()

    def test_successful_failed_candidate_path_restores(self):
        fixture = self.fixture()
        with patch.object(fixture, "replace"), patch.object(fixture, "restore") as restore:
            with patch.object(fixture, "observed", return_value=True) as observed, patch("builtins.print"):
                fixture.failure_rehearsal()
            observed.assert_called_once_with(fixture.candidate, "candidate", failed=True)
            restore.assert_called_once()

    def test_unhealthy_normal_candidate_restores_and_fails(self):
        fixture = self.fixture()
        with patch.object(fixture, "start"), patch.object(fixture, "replace"), patch.object(fixture, "restore") as restore:
            with patch.object(fixture, "observed", side_effect=[True, False]):
                with self.assertRaisesRegex(RuntimeError, "fixture candidate unhealthy"):
                    fixture.run()
            restore.assert_called_once()

    def test_scope_cleanup_only_recorded_id(self):
        fixture = self.fixture()
        fixture.container = "c" * 64
        with patch.object(drill, "docker") as command:
            fixture.stop()
            fixture.stop()
            self.assertEqual(command.call_args_list, [call("rm", "-f", "c" * 64)])


if __name__ == "__main__":
    unittest.main()
