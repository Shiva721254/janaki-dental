"""Disposable integration rehearsal. Fictional state only; no host adapter."""
import sqlite3
from dataclasses import dataclass, field
from enum import Enum, auto

from rehearsal_ledger import RehearsalLedger, Result


class Outcome(Enum):
    REJECTED = auto()
    CANCELLED = auto()
    SIMULATED_SUCCESS = auto()
    SIMULATED_RESTORED = auto()
    SIMULATED_HOLD = auto()
    UNRESOLVED = auto()


class Fault(Enum):
    NONE = auto()
    APPLY = auto()
    STARTUP = auto()
    VERIFY = auto()
    CANCEL = auto()


class RestoreFault(Enum):
    NONE = auto()
    EXCEPTION = auto()
    CANCEL = auto()
    IDENTITY = auto()
    HEALTH = auto()


class FictionalFailure(Exception):
    pass


class FictionalCancellation(Exception):
    pass


@dataclass(frozen=True)
class Fixture:
    approved: bool = True
    evidence_valid: bool = True
    rollback_available: bool = True
    before_attempt_cancel: bool = False
    after_marker_cancel: bool = False


@dataclass
class FictionalEffect:
    ledger: RehearsalLedger
    image: str = "baseline"
    healthy: bool = True
    fault: Fault = Fault.NONE
    restore_fault: RestoreFault = RestoreFault.NONE
    events: list[str] = field(default_factory=list)
    observed_attempt: tuple | None = None

    def observe_attempt(self, owner, approval):
        self.observed_attempt = RehearsalLedger(self.ledger.path).snapshot()
        active, consumed = self.observed_attempt
        return active == (owner, approval, "attempted") and approval in consumed

    def apply(self):
        self.events.append("apply")
        self.image = "candidate"
        if self.fault is Fault.APPLY:
            raise FictionalFailure()
        if self.fault is Fault.CANCEL:
            raise FictionalCancellation()
        self.events.append("startup")
        if self.fault is Fault.STARTUP:
            raise FictionalFailure()

    def verify_candidate(self):
        self.events.append("verify-candidate")
        return self.image == "candidate" and self.healthy and self.fault is not Fault.VERIFY

    def restore(self):
        self.events.append("restore")
        self.image = "baseline"
        if self.restore_fault is RestoreFault.EXCEPTION:
            raise FictionalFailure()
        if self.restore_fault is RestoreFault.CANCEL:
            raise FictionalCancellation()
        if self.restore_fault is RestoreFault.IDENTITY:
            self.image = "fictional-wrong"
        if self.restore_fault is RestoreFault.HEALTH:
            self.healthy = False

    def verify_baseline(self):
        self.events.append("verify-baseline")
        return self.image == "baseline" and self.healthy


class IntegratedRehearsal:
    def __init__(self, ledger: RehearsalLedger, effect: FictionalEffect):
        self.ledger = ledger
        self.effect = effect

    def run(self, owner: str, approval: str, fixture: Fixture) -> Outcome:
        try:
            if not self.ledger.reserve(owner, approval):
                return Outcome.REJECTED
            return self._reserved(owner, approval, fixture)
        except sqlite3.Error:
            return Outcome.UNRESOLVED

    def _eligible(self, fixture: Fixture):
        return all((fixture.approved, fixture.evidence_valid, fixture.rollback_available,
                    self.effect.image == "baseline", self.effect.healthy))

    def _reserved(self, owner: str, approval: str, fixture: Fixture):
        if not self._eligible(fixture) or fixture.before_attempt_cancel:
            outcome = Outcome.CANCELLED if fixture.before_attempt_cancel else Outcome.REJECTED
            return outcome if self.ledger.cancel(owner, approval) else Outcome.UNRESOLVED
        if not self.ledger.mark_attempted(owner, approval):
            return Outcome.UNRESOLVED
        if fixture.after_marker_cancel:
            return Outcome.UNRESOLVED
        if not self.effect.observe_attempt(owner, approval):
            return Outcome.UNRESOLVED
        return self._execute(owner, approval)

    def _execute(self, owner: str, approval: str):
        try:
            self.effect.apply()
            if not self.effect.verify_candidate():
                raise FictionalFailure()
        except (FictionalFailure, FictionalCancellation):
            return self._restore(owner, approval)
        return self._finish(owner, approval, Result.SUCCESS, Outcome.SIMULATED_SUCCESS)

    def _restore(self, owner: str, approval: str):
        try:
            self.effect.restore()
            verified = self.effect.verify_baseline()
        except (FictionalFailure, FictionalCancellation):
            verified = False
        result = Result.RESTORED if verified else Result.HOLD
        outcome = Outcome.SIMULATED_RESTORED if verified else Outcome.SIMULATED_HOLD
        return self._finish(owner, approval, result, outcome)

    def _finish(self, owner, approval, result, outcome):
        return outcome if self.ledger.finish(owner, approval, result) else Outcome.UNRESOLVED
