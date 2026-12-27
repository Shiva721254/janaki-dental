import sqlite3
import tempfile
import unittest
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from pathlib import Path
from threading import Barrier

from rehearsal_ledger import RehearsalLedger, Result


class RehearsalLedgerTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.path = Path(directory.name) / "fictional.sqlite"
        self.ledger = RehearsalLedger(self.path)
        self.ledger.initialize()

    def attempt(self):
        self.assertTrue(self.ledger.reserve("owner-a", "approval-a"))
        self.assertTrue(self.ledger.mark_attempted("owner-a", "approval-a"))

    def test_consumption_before_simulated_effect(self):
        self.attempt()
        reopened = RehearsalLedger(self.path)
        self.assertEqual(reopened.snapshot(), (("owner-a", "approval-a", "attempted"), ("approval-a",)))
        self.assertFalse(reopened.reserve("owner-b", "approval-b"))
        self.assertFalse(reopened.cancel("owner-a", "approval-a"))

    def test_completion_and_replay_after_reopen(self):
        self.attempt()
        self.assertTrue(self.ledger.finish("owner-a", "approval-a", Result.SUCCESS))
        reopened = RehearsalLedger(self.path)
        self.assertEqual(reopened.snapshot(), (None, ("approval-a",)))
        self.assertFalse(reopened.reserve("owner-b", "approval-a"))
        self.assertTrue(reopened.reserve("owner-b", "approval-b"))

    def test_restored_consumption(self):
        self.attempt()
        self.assertTrue(self.ledger.finish("owner-a", "approval-a", Result.RESTORED))
        self.assertFalse(RehearsalLedger(self.path).reserve("owner-b", "approval-a"))
        self.assertEqual(self.ledger.snapshot(), (None, ("approval-a",)))

    def test_hold_persists(self):
        self.attempt()
        self.assertTrue(self.ledger.finish("owner-a", "approval-a", Result.HOLD))
        reopened = RehearsalLedger(self.path)
        self.assertEqual(reopened.snapshot(), (("owner-a", "approval-a", "hold"), ("approval-a",)))
        self.assertFalse(reopened.reserve("owner-b", "approval-b"))
        self.assertFalse(reopened.finish("owner-a", "approval-a", Result.SUCCESS))

    def test_foreign_owner_and_repeat_rejected(self):
        self.assertTrue(self.ledger.reserve("owner-a", "approval-a"))
        self.assertFalse(self.ledger.mark_attempted("owner-b", "approval-a"))
        self.assertFalse(self.ledger.cancel("owner-b", "approval-a"))
        self.assertTrue(self.ledger.mark_attempted("owner-a", "approval-a"))
        self.assertFalse(self.ledger.mark_attempted("owner-a", "approval-a"))
        self.assertFalse(self.ledger.finish("owner-a", "approval-b", Result.SUCCESS))
        self.assertFalse(self.ledger.finish("owner-b", "approval-a", Result.SUCCESS))
        self.assertTrue(self.ledger.finish("owner-a", "approval-a", Result.SUCCESS))
        self.assertFalse(self.ledger.finish("owner-a", "approval-a", Result.SUCCESS))

    def test_cancel_before_attempt(self):
        self.assertTrue(self.ledger.reserve("owner-a", "approval-a"))
        self.assertFalse(self.ledger.finish("owner-a", "approval-a", Result.SUCCESS))
        self.assertTrue(self.ledger.cancel("owner-a", "approval-a"))
        self.assertEqual(self.ledger.snapshot(), (None, ()))
        self.assertTrue(RehearsalLedger(self.path).reserve("owner-b", "approval-a"))

    def test_reserved_restart_blocks_new_attempt(self):
        self.assertTrue(self.ledger.reserve("owner-a", "approval-a"))
        reopened = RehearsalLedger(self.path)
        self.assertFalse(reopened.reserve("owner-b", "approval-b"))
        self.assertEqual(reopened.snapshot(), (("owner-a", "approval-a", "reserved"), ()))

    def test_cancelled_owner_cannot_reappear(self):
        self.assertTrue(self.ledger.reserve("owner-a", "approval-a"))
        self.assertTrue(self.ledger.cancel("owner-a", "approval-a"))
        reopened = RehearsalLedger(self.path)
        self.assertFalse(reopened.reserve("owner-a", "approval-a"))
        self.assertTrue(reopened.reserve("owner-b", "approval-a"))
        self.assertFalse(reopened.mark_attempted("owner-a", "approval-a"))
        self.assertFalse(reopened.cancel("owner-a", "approval-a"))
        self.assertTrue(reopened.mark_attempted("owner-b", "approval-a"))

    def test_competing_connections(self):
        barrier = Barrier(2)
        def claim(owner):
            barrier.wait(timeout=5)
            return RehearsalLedger(self.path).reserve(owner, owner)
        with ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(claim, ("owner-a", "owner-b")))
        self.assertEqual(sorted(results), [False, True])
        self.assertEqual(self.ledger.snapshot()[1], ())

    def test_database_lock_fails_closed(self):
        with closing(sqlite3.connect(self.path)) as db:
            db.execute("BEGIN IMMEDIATE")
            with self.assertRaises(sqlite3.OperationalError):
                self.ledger.reserve("owner-a", "approval-a")
            db.rollback()
        self.assertEqual(self.ledger.snapshot(), (None, ()))

    def test_empty_identity_rejected(self):
        self.assertFalse(self.ledger.reserve("", "approval-a"))
        self.assertFalse(self.ledger.reserve("owner-a", ""))
        self.assertEqual(self.ledger.snapshot(), (None, ()))


if __name__ == "__main__":
    unittest.main()
