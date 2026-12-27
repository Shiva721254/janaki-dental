import sqlite3
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from integrated_rehearsal import Fault, FictionalEffect, Fixture, IntegratedRehearsal, Outcome, RestoreFault
from rehearsal_ledger import RehearsalLedger


class IntegratedTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.ledger = RehearsalLedger(Path(directory.name) / "fictional.sqlite")
        self.ledger.initialize()
        self.effect = FictionalEffect(self.ledger)
        self.runner = IntegratedRehearsal(self.ledger, self.effect)

    def run_fixture(self, fixture=Fixture(), owner="owner-a", approval="approval-a"):
        return self.runner.run(owner, approval, fixture)

    def test_invalid_fixtures_never_apply(self):
        fixtures = (Fixture(approved=False), Fixture(evidence_valid=False), Fixture(rollback_available=False))
        for i, fixture in enumerate(fixtures):
            self.assertIs(self.run_fixture(fixture, owner=f"owner-{i}"), Outcome.REJECTED)
        self.assertEqual(self.effect.events, [])
        self.assertEqual(self.ledger.snapshot(), (None, ()))

    def test_wrong_baseline_and_pre_attempt_cancel(self):
        self.effect.image = "fictional-other"
        self.assertIs(self.run_fixture(), Outcome.REJECTED)
        self.effect.image = "baseline"
        self.assertIs(self.run_fixture(Fixture(before_attempt_cancel=True), owner="owner-b"), Outcome.CANCELLED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot(), (None, ()))

    def test_success_and_observed_commit(self):
        self.assertIs(self.run_fixture(), Outcome.SIMULATED_SUCCESS)
        self.assertEqual(self.effect.observed_attempt, (("owner-a", "approval-a", "attempted"), ("approval-a",)))
        self.assertEqual(self.effect.events, ["apply", "startup", "verify-candidate"])
        self.assertEqual(self.ledger.snapshot(), (None, ("approval-a",)))
        self.effect.image = "baseline"
        self.assertIs(self.run_fixture(owner="owner-b"), Outcome.REJECTED)
        self.assertEqual(len(self.effect.events), 3)

    def test_competing_reservation(self):
        self.assertTrue(self.ledger.reserve("owner-other", "approval-other"))
        self.assertIs(self.run_fixture(), Outcome.REJECTED)
        self.assertEqual(self.effect.events, [])
        self.assertEqual(self.ledger.snapshot(), (("owner-other", "approval-other", "reserved"), ()))

    def test_actual_fake_failures_restore_once(self):
        for fault in (Fault.APPLY, Fault.STARTUP, Fault.VERIFY, Fault.CANCEL):
            self.effect.fault = fault
            self.effect.events.clear()
            self.assertIs(self.run_fixture(owner=fault.name, approval=fault.name), Outcome.SIMULATED_RESTORED)
            self.assertEqual(self.effect.events.count("restore"), 1)
            self.assertEqual(self.effect.events[-1], "verify-baseline")
            self.assertEqual(self.effect.image, "baseline")
            self.assertIn(fault.name, self.ledger.snapshot()[1])

    def check_hold(self, fault):
        self.effect.fault = Fault.APPLY
        self.effect.restore_fault = fault
        self.assertIs(self.run_fixture(), Outcome.SIMULATED_HOLD)
        self.assertEqual(self.effect.events.count("restore"), 1)
        self.assertEqual(self.ledger.snapshot()[0][-1], "hold")
        self.assertIs(self.run_fixture(owner="owner-b", approval="approval-b"), Outcome.REJECTED)

    def test_restore_exception_holds(self):
        self.check_hold(RestoreFault.EXCEPTION)

    def test_restore_cancellation_holds(self):
        self.check_hold(RestoreFault.CANCEL)

    def test_wrong_restored_identity_holds(self):
        self.check_hold(RestoreFault.IDENTITY)

    def test_unhealthy_restoration_holds(self):
        self.check_hold(RestoreFault.HEALTH)

    def test_failed_mark_has_no_effect(self):
        with patch.object(self.ledger, "mark_attempted", return_value=False):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot(), (("owner-a", "approval-a", "reserved"), ()))

    def test_mark_error_has_no_effect(self):
        with patch.object(self.ledger, "mark_attempted", side_effect=sqlite3.OperationalError):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)

    def test_mark_commit_then_response_loss(self):
        mark = self.ledger.mark_attempted
        def mark_then_raise(*args):
            mark(*args)
            raise sqlite3.OperationalError()
        with patch.object(self.ledger, "mark_attempted", side_effect=mark_then_raise):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot(), (("owner-a", "approval-a", "attempted"), ("approval-a",)))

    def test_cancel_between_marker_and_effect(self):
        self.assertIs(self.run_fixture(Fixture(after_marker_cancel=True)), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot()[0][-1], "attempted")
        self.assertIs(self.run_fixture(owner="owner-b", approval="approval-b"), Outcome.REJECTED)

    def test_observation_error_has_no_effect(self):
        with patch.object(self.effect, "observe_attempt", side_effect=sqlite3.OperationalError):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot()[0][-1], "attempted")

    def test_observation_false_has_no_effect(self):
        with patch.object(self.effect, "observe_attempt", return_value=False):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot()[0][-1], "attempted")

    def test_reserve_error_has_no_effect(self):
        with patch.object(self.ledger, "reserve", side_effect=sqlite3.OperationalError):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot(), (None, ()))

    def test_cancel_error_has_no_effect(self):
        with patch.object(self.ledger, "cancel", side_effect=sqlite3.OperationalError):
            self.assertIs(self.run_fixture(Fixture(before_attempt_cancel=True)), Outcome.UNRESOLVED)
        self.assertFalse(self.effect.events)
        self.assertEqual(self.ledger.snapshot()[0][-1], "reserved")

    def test_finish_error_is_not_success(self):
        with patch.object(self.ledger, "finish", side_effect=sqlite3.OperationalError):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertEqual(self.ledger.snapshot()[0][-1], "attempted")
        self.assertIs(self.run_fixture(owner="owner-b", approval="approval-b"), Outcome.REJECTED)

    def test_finish_false_is_not_restored(self):
        self.effect.fault = Fault.VERIFY
        with patch.object(self.ledger, "finish", return_value=False):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertEqual(self.effect.events.count("restore"), 1)
        self.assertEqual(self.ledger.snapshot()[0][-1], "attempted")

    def test_finish_commit_then_response_loss(self):
        finish = self.ledger.finish
        def finish_then_raise(*args):
            finish(*args)
            raise sqlite3.OperationalError()
        with patch.object(self.ledger, "finish", side_effect=finish_then_raise):
            self.assertIs(self.run_fixture(), Outcome.UNRESOLVED)
        self.assertEqual(self.ledger.snapshot(), (None, ("approval-a",)))
        self.assertIs(self.run_fixture(owner="owner-b"), Outcome.REJECTED)


if __name__ == "__main__":
    unittest.main()
