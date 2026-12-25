-- Candidate one-time evidence reservation, NOT a key release authorization or active escrow.
BEGIN;
CREATE UNIQUE INDEX IF NOT EXISTS offline_recovery_step_up_challenge_evidence_idx
    ON access.offline_recovery_step_up (challenge_id, evidence_id);
CREATE TABLE IF NOT EXISTS access.offline_recovery_candidate_reservation (
    challenge_id UUID PRIMARY KEY REFERENCES access.offline_recovery_consumption(challenge_id),
    reservation_id UUID NOT NULL UNIQUE CHECK (reservation_id <> '00000000-0000-0000-0000-000000000000'),
    evidence_id UUID NOT NULL UNIQUE,
    reserved_utc TIMESTAMPTZ NOT NULL,
    FOREIGN KEY (challenge_id, evidence_id) REFERENCES access.offline_recovery_step_up (challenge_id, evidence_id)
);
GRANT SELECT, INSERT ON TABLE access.offline_recovery_candidate_reservation TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE access.offline_recovery_candidate_reservation FROM janaki_clinic_app;
COMMIT;
