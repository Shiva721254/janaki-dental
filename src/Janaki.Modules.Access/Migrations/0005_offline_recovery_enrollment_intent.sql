-- Candidate enrollment intent only: no recoverable material and no completed enrollment state.
BEGIN;
CREATE TABLE IF NOT EXISTS access.offline_recovery_enrollment_intent (
    intent_id UUID PRIMARY KEY CHECK (intent_id <> '00000000-0000-0000-0000-000000000000'),
    recovery_version BIGINT NOT NULL CHECK (recovery_version = 1),
    account_id UUID NOT NULL REFERENCES access.staff_account(account_id),
    device_id TEXT NOT NULL REFERENCES access.registered_device(device_id),
    partition_name TEXT NOT NULL CHECK (partition_name = 'reception_schedule'),
    session_id UUID NOT NULL REFERENCES access.session(session_id),
    intended_roles TEXT[] NOT NULL CHECK (
        cardinality(intended_roles) BETWEEN 1 AND 5
        AND intended_roles <@ ARRAY['Receptionist','Dentist','DentalAssistant','Administrator','Owner']::TEXT[]
        AND array_position(intended_roles, NULL) IS NULL
    ),
    device_credential_version INTEGER NOT NULL CHECK (device_credential_version > 0),
    account_stamp_digest BYTEA NOT NULL CHECK (octet_length(account_stamp_digest) = 32),
    mfa_verified_utc TIMESTAMPTZ NOT NULL,
    created_utc TIMESTAMPTZ NOT NULL CHECK (mfa_verified_utc <= created_utc),
    UNIQUE (account_id, device_id, partition_name)
);
GRANT SELECT, INSERT ON TABLE access.offline_recovery_enrollment_intent TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE access.offline_recovery_enrollment_intent FROM janaki_clinic_app;
COMMIT;
