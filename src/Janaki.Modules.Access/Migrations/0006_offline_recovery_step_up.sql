-- Durable one-time evidence only. No escrow key, recipient envelope, or release authorization.
BEGIN;
CREATE TABLE IF NOT EXISTS access.offline_recovery_step_up (
    challenge_id UUID PRIMARY KEY REFERENCES access.offline_recovery_challenge(challenge_id),
    evidence_id UUID NOT NULL UNIQUE CHECK (evidence_id <> '00000000-0000-0000-0000-000000000000'),
    device_credential_version INTEGER NOT NULL CHECK (device_credential_version > 0),
    account_stamp_digest BYTEA NOT NULL CHECK (octet_length(account_stamp_digest) = 32),
    verified_utc TIMESTAMPTZ NOT NULL,
    expires_utc TIMESTAMPTZ NOT NULL,
    recorded_utc TIMESTAMPTZ NOT NULL,
    CHECK (verified_utc <= recorded_utc AND recorded_utc < expires_utc),
    CHECK (expires_utc <= verified_utc + INTERVAL '1 minute')
);
GRANT SELECT, INSERT ON TABLE access.offline_recovery_step_up TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE access.offline_recovery_step_up FROM janaki_clinic_app;
COMMIT;
