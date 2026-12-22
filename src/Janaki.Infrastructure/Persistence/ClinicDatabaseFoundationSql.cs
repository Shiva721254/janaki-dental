namespace Janaki.Infrastructure.Persistence;

public static class ClinicDatabaseFoundationSql
{
    public const string ProvisionSixSchemasSql = """
        CREATE SCHEMA IF NOT EXISTS patients;
        CREATE SCHEMA IF NOT EXISTS appointments;
        CREATE SCHEMA IF NOT EXISTS clinical;
        CREATE SCHEMA IF NOT EXISTS billing;
        CREATE SCHEMA IF NOT EXISTS catalogue;
        CREATE SCHEMA IF NOT EXISTS access;
        """;

    public const string ProvisionSeparatedRolesSql = """
        REVOKE CONNECT ON DATABASE janaki_clinic FROM PUBLIC;
        REVOKE CREATE ON SCHEMA public FROM PUBLIC;

        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                CREATE ROLE janaki_clinic_app LOGIN PASSWORD 'synthetic-clinic-app-pw';
            END IF;
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_public_app') THEN
                CREATE ROLE janaki_public_app LOGIN PASSWORD 'synthetic-public-app-pw';
            END IF;
        END $$;

        GRANT CONNECT ON DATABASE janaki_clinic TO janaki_clinic_app;
        GRANT USAGE ON SCHEMA patients, appointments, clinical, billing, catalogue, access TO janaki_clinic_app;
        GRANT SELECT, INSERT, UPDATE ON TABLE appointments.chair_reservation TO janaki_clinic_app;
        """;

    public const string ProvisionPublicDatabaseSql = """
        CREATE DATABASE janaki_public;
        REVOKE CONNECT ON DATABASE janaki_public FROM PUBLIC;
        GRANT CONNECT ON DATABASE janaki_public TO janaki_public_app;
        """;
}
