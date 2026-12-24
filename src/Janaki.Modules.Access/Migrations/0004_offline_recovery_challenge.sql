-- Candidate P03 recovery challenge metadata. No escrow ciphertext or key material.
BEGIN;
CREATE TABLE IF NOT EXISTS access.offline_recovery_challenge (
    challenge_id UUID PRIMARY KEY CHECK (challenge_id <> '00000000-0000-0000-0000-000000000000'),
    recovery_record_id UUID NOT NULL CHECK (recovery_record_id <> '00000000-0000-0000-0000-000000000000'),
    recovery_version BIGINT NOT NULL CHECK (recovery_version > 0),
    account_id UUID NOT NULL REFERENCES access.staff_account(account_id),
    device_id TEXT NOT NULL REFERENCES access.registered_device(device_id),
    partition_name TEXT NOT NULL CHECK (partition_name = 'reception_schedule'),
    session_id UUID NOT NULL REFERENCES access.session(session_id),
    mfa_verified_utc TIMESTAMPTZ NOT NULL,
    recipient_thumbprint TEXT NOT NULL CHECK (recipient_thumbprint COLLATE "C" ~ '^[0-9A-F]{64}$'),
    issued_utc TIMESTAMPTZ NOT NULL,
    expires_utc TIMESTAMPTZ NOT NULL,
    CHECK (mfa_verified_utc <= issued_utc AND issued_utc < expires_utc),
    CHECK (expires_utc <= issued_utc + INTERVAL '2 minutes')
);
CREATE TABLE IF NOT EXISTS access.offline_recovery_consumption (
    challenge_id UUID PRIMARY KEY REFERENCES access.offline_recovery_challenge(challenge_id),
    consumed_utc TIMESTAMPTZ NOT NULL
);
GRANT SELECT, INSERT ON TABLE access.offline_recovery_challenge, access.offline_recovery_consumption TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE access.offline_recovery_challenge, access.offline_recovery_consumption FROM janaki_clinic_app;
COMMIT;
