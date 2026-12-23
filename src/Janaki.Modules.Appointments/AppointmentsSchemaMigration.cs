namespace Janaki.Modules.Appointments;

public static class AppointmentsSchemaMigration
{
    public const string InitialSchemaSql = """
        CREATE EXTENSION IF NOT EXISTS btree_gist;
        CREATE SCHEMA IF NOT EXISTS appointments;

        CREATE TABLE IF NOT EXISTS appointments.chair_reservation (
            reservation_id UUID PRIMARY KEY,
            chair_number INTEGER NOT NULL CHECK (chair_number > 0),
            start_utc TIMESTAMPTZ NOT NULL,
            end_utc TIMESTAMPTZ NOT NULL,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            CONSTRAINT chk_chair_reservation_window CHECK (end_utc > start_utc),
            CONSTRAINT excl_chair_active_overlap
                EXCLUDE USING gist (
                    chair_number WITH =,
                    tstzrange(start_utc, end_utc, '[)') WITH &&
                )
                WHERE (is_active = TRUE)
        );
        """;
}
