"""Synthetic transaction policy model; no host, network, Docker or credentials."""
from dataclasses import dataclass, field
from enum import Enum, auto
from threading import Lock


class Outcome(Enum):
    REJECTED = auto()
    CANCELLED = auto()
    SIMULATED_SUCCESS = auto()
    SIMULATED_ROLLBACK = auto()
    MANUAL_INTERVENTION = auto()


class Fault(Enum):
    NONE = auto()
    BEFORE_MUTATION = auto()
    APPLY = auto()
    STARTUP = auto()
    VERIFY = auto()
    AFTER_MUTATION = auto()
    RESTORE = auto()
    RESTORE_VERIFY = auto()
    RESTORE_CANCEL = auto()


@dataclass(frozen=True)
class Fixture:
    """All values are fictional; booleans are not authentication evidence."""
    approval_id: str = "fictional-a"
    approved: bool = True
    evidence_valid: bool = True
    baseline_matches: bool = True
    rollback_available: bool = True
    fault: Fault = Fault.NONE


@dataclass
class Simulation:
    image: str = "baseline"
    consumed: set[str] = field(default_factory=set)
    effects: list[str] = field(default_factory=list)
    hold: bool = False
    lease: Lock = field(default_factory=Lock, repr=False)

    def eligible(self, fixture: Fixture) -> bool:
        return all((not self.hold, bool(fixture.approval_id), fixture.approved,
                    fixture.evidence_valid, fixture.baseline_matches,
                    fixture.rollback_available, self.image == "baseline",
                    fixture.approval_id not in self.consumed))

    def rehearse(self, fixture: Fixture) -> Outcome:
        if not self.lease.acquire(blocking=False):
            return Outcome.REJECTED
        try:
            if not self.eligible(fixture):
                return Outcome.REJECTED
            if fixture.fault is Fault.BEFORE_MUTATION:
                return Outcome.CANCELLED
            return self._attempt(fixture)
        finally:
            self.lease.release()

    def _attempt(self, fixture: Fixture) -> Outcome:
        self.consumed.add(fixture.approval_id)
        self.effects.append("simulated-apply")
        self.image = "candidate"
        if fixture.fault is Fault.NONE:
            self.effects.append("simulated-verify")
            return Outcome.SIMULATED_SUCCESS
        return self._restore(fixture.fault)

    def _restore(self, fault: Fault) -> Outcome:
        self.effects.append("simulated-restore")
        if fault in (Fault.RESTORE, Fault.RESTORE_CANCEL):
            return self._manual_intervention()
        self.image = "baseline"
        self.effects.append("simulated-restore-verify")
        if fault is Fault.RESTORE_VERIFY:
            return self._manual_intervention()
        return Outcome.SIMULATED_ROLLBACK

    def _manual_intervention(self) -> Outcome:
        self.hold = True
        return Outcome.MANUAL_INTERVENTION
