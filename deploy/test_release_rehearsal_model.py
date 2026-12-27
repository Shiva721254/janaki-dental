import unittest
from dataclasses import replace

from release_rehearsal_model import Fault, Fixture, Outcome, Simulation


class RehearsalModelTests(unittest.TestCase):
    def test_preflight_has_no_effects(self):
        invalid = (replace(Fixture(), approval_id=""), Fixture(approved=False),
                   Fixture(evidence_valid=False), Fixture(baseline_matches=False),
                   Fixture(rollback_available=False))
        for fixture in invalid:
            with self.subTest(fixture=fixture):
                state = Simulation()
                self.assertIs(state.rehearse(fixture), Outcome.REJECTED)
                self.assertEqual(state.effects, [])
                self.assertEqual(state.consumed, set())
                self.assertEqual(state.image, "baseline")

    def test_success_and_replay(self):
        state = Simulation()
        self.assertIs(state.rehearse(Fixture()), Outcome.SIMULATED_SUCCESS)
        self.assertEqual(state.image, "candidate")
        self.assertEqual(state.effects, ["simulated-apply", "simulated-verify"])
        state.image = "baseline"
        self.assertIs(state.rehearse(Fixture()), Outcome.REJECTED)
        self.assertEqual(len(state.effects), 2)

    def test_wrong_live_baseline(self):
        state = Simulation(image="fictional-other")
        self.assertIs(state.rehearse(Fixture()), Outcome.REJECTED)
        self.assertFalse(state.effects)

    def test_exclusive_lease(self):
        state = Simulation()
        with state.lease:
            self.assertIs(state.rehearse(Fixture()), Outcome.REJECTED)
            self.assertTrue(state.lease.locked())
            self.assertFalse(state.effects)
        self.assertIs(state.rehearse(Fixture()), Outcome.SIMULATED_SUCCESS)
        self.assertFalse(state.lease.locked())

    def test_cancellation_before_apply(self):
        state = Simulation()
        self.assertIs(state.rehearse(Fixture(fault=Fault.BEFORE_MUTATION)), Outcome.CANCELLED)
        self.assertFalse(state.effects)
        self.assertFalse(state.consumed)
        self.assertFalse(state.lease.locked())

    def test_apply_startup_verify_and_cancel_rollback(self):
        for fault in (Fault.APPLY, Fault.STARTUP, Fault.VERIFY, Fault.AFTER_MUTATION):
            with self.subTest(fault=fault):
                state = Simulation()
                self.assertIs(state.rehearse(Fixture(fault=fault)), Outcome.SIMULATED_ROLLBACK)
                self.assertEqual(state.image, "baseline")
                self.assertEqual(state.effects.count("simulated-restore"), 1)
                self.assertIn("simulated-restore-verify", state.effects)
                self.assertIs(state.rehearse(Fixture()), Outcome.REJECTED)
                self.assertFalse(state.lease.locked())

    def test_restore_failure_requires_intervention(self):
        for fault in (Fault.RESTORE, Fault.RESTORE_VERIFY, Fault.RESTORE_CANCEL):
            with self.subTest(fault=fault):
                state = Simulation()
                self.assertIs(state.rehearse(Fixture(fault=fault)), Outcome.MANUAL_INTERVENTION)
                self.assertTrue(state.hold)
                self.assertEqual(state.effects.count("simulated-restore"), 1)
                self.assertIs(state.rehearse(Fixture(approval_id="fictional-b")), Outcome.REJECTED)
                self.assertFalse(state.lease.locked())


if __name__ == "__main__":
    unittest.main()
