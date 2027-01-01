namespace Janaki.Infrastructure.Persistence;

public static class RecallReminderSchemaMigration
{
    public const string MigrationId = "0006_recall_reminders";

    public const string Sql = """
        CREATE SCHEMA IF NOT EXISTS appointments;

        CREATE TABLE IF NOT EXISTS appointments.recall_reminder (
            recall_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            due_date DATE NOT NULL,
            reason TEXT NOT NULL,
            status TEXT NOT NULL CHECK (status IN ('pending','contacted','scheduled','dismissed')),
            notes TEXT NULL,
            created_by_account_id UUID NOT NULL,
            created_utc TIMESTAMPTZ NOT NULL,
            updated_by_account_id UUID NULL,
            updated_utc TIMESTAMPTZ NULL
        );

        CREATE INDEX IF NOT EXISTS ix_appointments_recall_reminder_due_status
            ON appointments.recall_reminder(due_date, status);

        CREATE INDEX IF NOT EXISTS ix_appointments_recall_reminder_patient_due
            ON appointments.recall_reminder(patient_id, due_date);

        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                GRANT USAGE ON SCHEMA appointments TO janaki_clinic_app;
                REVOKE CREATE ON SCHEMA appointments FROM janaki_clinic_app;
                GRANT SELECT, INSERT, UPDATE ON TABLE appointments.recall_reminder TO janaki_clinic_app;
                REVOKE DELETE, TRUNCATE ON TABLE appointments.recall_reminder FROM janaki_clinic_app;
            END IF;
        END $$;
        """;
}
