namespace Janaki.Infrastructure.Persistence;

public static class AccessSchemaMigration
{
    public const string MigrationId = "0002_access_identity_sessions_devices_audit_r02";

    public const string UpSql = """
        CREATE SCHEMA IF NOT EXISTS access;

        CREATE TABLE IF NOT EXISTS access.bootstrap_state (
            singleton_id SMALLINT PRIMARY KEY CHECK (singleton_id = 1),
            completed_utc TIMESTAMPTZ NOT NULL,
            owner_account_id UUID NOT NULL
        );

        CREATE TABLE IF NOT EXISTS access.staff_account (
            account_id UUID PRIMARY KEY,
            username TEXT NOT NULL UNIQUE,
            display_name TEXT NOT NULL,
            password_hash TEXT NOT NULL,
            security_stamp TEXT NOT NULL,
            totp_secret_protected TEXT NOT NULL,
            last_totp_step BIGINT NOT NULL DEFAULT -1,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            failed_login_count INTEGER NOT NULL DEFAULT 0,
            lockout_end_utc TIMESTAMPTZ NULL
        );

        CREATE TABLE IF NOT EXISTS access.staff_role (
            account_id UUID NOT NULL REFERENCES access.staff_account(account_id) ON DELETE CASCADE,
            role_name TEXT NOT NULL,
            PRIMARY KEY (account_id, role_name)
        );

        CREATE TABLE IF NOT EXISTS access.registered_device (
            device_id TEXT PRIMARY KEY,
            label TEXT NOT NULL,
            credential_hash TEXT NOT NULL,
            credential_version INTEGER NOT NULL DEFAULT 1,
            is_shared_workstation BOOLEAN NOT NULL DEFAULT TRUE,
            is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
            last_contact_utc TIMESTAMPTZ NOT NULL
        );

        CREATE TABLE IF NOT EXISTS access.session (
            session_id UUID PRIMARY KEY,
            token_hash TEXT NOT NULL UNIQUE,
            account_id UUID NOT NULL REFERENCES access.staff_account(account_id),
            account_security_stamp TEXT NOT NULL,
            device_id TEXT NOT NULL REFERENCES access.registered_device(device_id),
            device_credential_version INTEGER NOT NULL DEFAULT 1,
            issued_utc TIMESTAMPTZ NOT NULL,
            last_seen_utc TIMESTAMPTZ NOT NULL,
            expires_utc TIMESTAMPTZ NOT NULL,
            revoked_utc TIMESTAMPTZ NULL,
            mfa_verified_utc TIMESTAMPTZ NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_access_session_account_id ON access.session(account_id);
        CREATE INDEX IF NOT EXISTS ix_access_session_device_id ON access.session(device_id);

        CREATE TABLE IF NOT EXISTS access.recovery_code (
            code_id UUID PRIMARY KEY,
            account_id UUID NOT NULL REFERENCES access.staff_account(account_id) ON DELETE CASCADE,
            code_hash TEXT NOT NULL,
            used_utc TIMESTAMPTZ NULL
        );

        CREATE INDEX IF NOT EXISTS ix_access_recovery_code_account_hash ON access.recovery_code(account_id, code_hash);

        CREATE TABLE IF NOT EXISTS access.activity (
            activity_id UUID PRIMARY KEY,
            occurred_utc TIMESTAMPTZ NOT NULL,
            actor_account_id UUID NULL,
            transmitting_account_id UUID NULL,
            action TEXT NOT NULL,
            resource_type TEXT NOT NULL,
            resource_id TEXT NOT NULL,
            outcome TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_access_activity_occurred_utc ON access.activity(occurred_utc DESC);
        """;

    public const string GrantRuntimeRoleSql = """
        GRANT USAGE ON SCHEMA access TO janaki_clinic_app;
        REVOKE CREATE ON SCHEMA access FROM janaki_clinic_app;
        GRANT SELECT, INSERT ON TABLE access.bootstrap_state TO janaki_clinic_app;
        REVOKE UPDATE, DELETE, TRUNCATE ON TABLE access.bootstrap_state FROM janaki_clinic_app;
        GRANT SELECT, INSERT, UPDATE ON TABLE access.staff_account TO janaki_clinic_app;
        GRANT SELECT, INSERT, DELETE ON TABLE access.staff_role TO janaki_clinic_app;
        GRANT SELECT, INSERT, UPDATE ON TABLE access.registered_device TO janaki_clinic_app;
        GRANT SELECT, INSERT, UPDATE ON TABLE access.session TO janaki_clinic_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE access.recovery_code TO janaki_clinic_app;
        GRANT SELECT, INSERT ON TABLE access.activity TO janaki_clinic_app;
        REVOKE UPDATE, DELETE, TRUNCATE ON TABLE access.activity FROM janaki_clinic_app;
        """;
}
