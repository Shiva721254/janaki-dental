namespace Janaki.Infrastructure.Persistence;

public static class PublicRequestInboxSchemaMigration
{
    public const string MigrationId = "0005_public_request_inbox";

    public const string Sql = """
        CREATE SCHEMA IF NOT EXISTS appointments;

        CREATE TABLE IF NOT EXISTS appointments.public_request_inbox (
            external_request_id UUID PRIMARY KEY,
            payload_hash TEXT NOT NULL,
            requester_label TEXT NOT NULL,
            preferred_treatment_code TEXT NOT NULL,
            preferred_date DATE NOT NULL,
            preferred_window TEXT NOT NULL,
            status TEXT NOT NULL CHECK (status IN ('pending_review','reviewed_as_draft','dismissed')),
            submitted_utc TIMESTAMPTZ NOT NULL,
            pulled_utc TIMESTAMPTZ NOT NULL,
            reviewed_by_account_id UUID NULL,
            reviewed_utc TIMESTAMPTZ NULL,
            review_note TEXT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_appointments_public_request_inbox_pending
            ON appointments.public_request_inbox(status, preferred_date, submitted_utc);

        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                GRANT USAGE ON SCHEMA appointments TO janaki_clinic_app;
                REVOKE CREATE ON SCHEMA appointments FROM janaki_clinic_app;
                GRANT SELECT, INSERT, UPDATE ON TABLE appointments.public_request_inbox TO janaki_clinic_app;
                REVOKE DELETE, TRUNCATE ON TABLE appointments.public_request_inbox FROM janaki_clinic_app;
            END IF;
        END $$;
        """;
}
