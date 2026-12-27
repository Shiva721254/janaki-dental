"""Disposable SQLite rehearsal ledger. No deployment operations or real approvals."""
import sqlite3
from contextlib import closing, contextmanager
from enum import Enum
from pathlib import Path


SCHEMA = """
CREATE TABLE IF NOT EXISTS active (
    slot INTEGER PRIMARY KEY CHECK (slot = 1),
    owner TEXT NOT NULL CHECK (length(owner) > 0),
    approval TEXT NOT NULL CHECK (length(approval) > 0),
    phase TEXT NOT NULL CHECK (phase IN ('reserved', 'attempted', 'hold'))
);
CREATE TABLE IF NOT EXISTS consumed (
    approval TEXT PRIMARY KEY NOT NULL
);
CREATE TABLE IF NOT EXISTS used_owners (
    owner TEXT PRIMARY KEY NOT NULL
);
"""

RESERVE = """INSERT OR IGNORE INTO active
    SELECT 1, ?, ?, 'reserved' WHERE NOT EXISTS
    (SELECT 1 FROM consumed WHERE approval = ?) AND NOT EXISTS
    (SELECT 1 FROM used_owners WHERE owner = ?)"""


class Result(Enum):
    SUCCESS = "simulated-success"
    RESTORED = "simulated-restored"
    HOLD = "manual-intervention"


class RehearsalLedger:
    def __init__(self, path: Path):
        self.path = path

    def initialize(self):
        with closing(sqlite3.connect(self.path)) as db:
            db.executescript(SCHEMA)

    @contextmanager
    def _transaction(self):
        with closing(sqlite3.connect(self.path, timeout=1)) as db:
            with db:
                db.execute("BEGIN IMMEDIATE")
                yield db

    def reserve(self, owner: str, approval: str) -> bool:
        if not owner or not approval:
            return False
        with self._transaction() as db:
            if db.execute(RESERVE, (owner, approval, approval, owner)).rowcount != 1:
                return False
            db.execute("INSERT INTO used_owners (owner) VALUES (?)", (owner,))
            return True

    def mark_attempted(self, owner: str, approval: str) -> bool:
        with self._transaction() as db:
            query = """UPDATE active SET phase = 'attempted'
                WHERE owner = ? AND approval = ? AND phase = 'reserved'"""
            if db.execute(query, (owner, approval)).rowcount != 1:
                return False
            db.execute("INSERT INTO consumed (approval) VALUES (?)", (approval,))
            return True

    def cancel(self, owner: str, approval: str) -> bool:
        with self._transaction() as db:
            query = """DELETE FROM active WHERE owner = ? AND approval = ?
                AND phase = 'reserved'"""
            return db.execute(query, (owner, approval)).rowcount == 1

    def finish(self, owner: str, approval: str, outcome: Result) -> bool:
        if outcome not in (Result.SUCCESS, Result.RESTORED, Result.HOLD):
            return False
        with self._transaction() as db:
            clause = " WHERE owner = ? AND approval = ? AND phase = 'attempted'"
            action = "UPDATE active SET phase = 'hold'" if outcome is Result.HOLD else "DELETE FROM active"
            return db.execute(action + clause, (owner, approval)).rowcount == 1

    def snapshot(self):
        with closing(sqlite3.connect(self.path)) as db:
            with db:
                db.execute("BEGIN")
                active = db.execute("SELECT owner, approval, phase FROM active").fetchone()
                consumed = db.execute("SELECT approval FROM consumed ORDER BY approval").fetchall()
                return active, tuple(row[0] for row in consumed)
