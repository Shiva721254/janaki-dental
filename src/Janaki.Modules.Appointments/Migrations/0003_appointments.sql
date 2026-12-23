-- P03 actual appointment aggregate. The P01 proof table is retained unchanged.
BEGIN;
CREATE EXTENSION IF NOT EXISTS btree_gist;
CREATE TABLE IF NOT EXISTS appointments.appointment (
    appointment_id UUID PRIMARY KEY,
    patient_id UUID NOT NULL,
    dentist_account_id UUID NOT NULL,
    treatment_id UUID NULL,
    chair_number INTEGER NOT NULL CHECK (chair_number > 0),
    start_utc TIMESTAMPTZ NOT NULL,
    end_utc TIMESTAMPTZ NOT NULL CHECK (end_utc > start_utc),
    status TEXT NOT NULL CHECK (length(status) > 0 AND status = lower(btrim(status))),
    row_version BIGINT NOT NULL DEFAULT 1 CHECK (row_version > 0),
    CONSTRAINT excl_appointment_active_chair_overlap
        EXCLUDE USING gist (
            chair_number WITH =,
            tstzrange(start_utc, end_utc, '[)') WITH &&
        ) WHERE (status NOT IN ('cancelled', 'no_show'))
);
CREATE INDEX IF NOT EXISTS ix_appointment_start ON appointments.appointment (start_utc);
CREATE INDEX IF NOT EXISTS ix_appointment_patient ON appointments.appointment (patient_id);
GRANT SELECT, INSERT, UPDATE ON appointments.appointment TO janaki_clinic_app;
REVOKE DELETE, TRUNCATE ON appointments.appointment FROM janaki_clinic_app;
COMMIT;
