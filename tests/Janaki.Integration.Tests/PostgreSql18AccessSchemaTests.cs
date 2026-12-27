using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18AccessSchemaTests : IAsyncLifetime
{
    private const string BootstrapToken = "pg-bootstrap-secret-2026";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-migrator-pw")
        .Build();

    private string _runtimeConnectionString = string.Empty;
    private string _dpKeysDir = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsMigratorAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.UpSql);
        await ExecuteAsMigratorAsync(CreateRuntimeRoleSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.GrantRuntimeRoleSql);
        _runtimeConnectionString = BuildRuntimeConnectionString();
        _dpKeysDir = Path.Combine(Path.GetTempPath(), $"janaki-dpkeys-{Guid.NewGuid():N}");
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task SharedClinicTransactionCommitsAuditOnSuccess()
    {
        using var provider = BuildRuntimeServiceProvider();
        using var scope = provider.CreateScope();
        var tx = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();
        var audit = scope.ServiceProvider.GetRequiredService<IActivityAuditPort>();
        Assert.True(await tx.ExecuteAsync(ct => AppendAuditAsync(audit, ct), CancellationToken.None));
        Assert.Equal(1L, await CountRowsAsync("access.activity"));
    }

    [Fact]
    public async Task SharedClinicTransactionRollsBackAuditOnFailure()
    {
        using var provider = BuildRuntimeServiceProvider();
        using var scope = provider.CreateScope();
        var tx = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();
        var audit = scope.ServiceProvider.GetRequiredService<IActivityAuditPort>();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            tx.ExecuteAsync(ct => AppendThenFailAsync(audit, ct), CancellationToken.None));
        Assert.Equal(0L, await CountRowsAsync("access.activity"));
        Assert.True(await tx.ExecuteAsync(ct => AppendAuditAsync(audit, ct), CancellationToken.None));
    }

    private static async Task<bool> AppendAuditAsync(IActivityAuditPort audit, CancellationToken ct)
    {
        await audit.RecordAsync(null, "test.atomic", "synthetic", Guid.NewGuid().ToString(), "allowed", ct);
        return true;
    }

    private static async Task<bool> AppendThenFailAsync(IActivityAuditPort audit, CancellationToken ct)
    {
        await AppendAuditAsync(audit, ct);
        throw new InvalidOperationException("Synthetic transaction failure.");
    }

    [Fact]
    public async Task AccessMigrationIsRepeatableAndProvisionsAllAccessTables()
    {
        await ExecuteAsMigratorAsync(AccessSchemaMigration.UpSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.GrantRuntimeRoleSql);
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'access';", conn);
        Assert.Equal(7L, Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ClinicRuntimeRoleIsDeniedUpdateAndDeleteOnAppendOnlyActivityTable()
    {
        using var provider = BuildRuntimeServiceProvider();
        await provider.GetRequiredService<IActivityAuditPort>().RecordAsync(null, "test.event", "system", "r1", "allowed", CancellationToken.None);
        await using var conn = new NpgsqlConnection(_runtimeConnectionString);
        await conn.OpenAsync();
        var updateEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "UPDATE access.activity SET outcome = 'tampered';"));
        var deleteEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "DELETE FROM access.activity;"));
        Assert.Equal("42501", updateEx.SqlState);
        Assert.Equal("42501", deleteEx.SqlState);
    }

    [Fact]
    public async Task ConcurrentBootstrapAttemptsProduceExactlyOneWinnerInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var t1 = TryBootstrapInNewScopeAsync("owner.a", "pg-boot-a");
        var t2 = TryBootstrapInNewScopeAsync("owner.b", "pg-boot-b");
        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1L, await CountRowsAsync("access.bootstrap_state"));
        Assert.Equal(1L, await CountRowsAsync("access.staff_account"));
        Assert.Equal(1L, await CountRowsAsync("access.registered_device"));
        Assert.Equal(1L, await CountRowsAsync("access.activity WHERE outcome = 'allowed'"));
        Assert.Equal(1L, await CountRowsAsync("access.activity WHERE outcome = 'denied:bootstrap_already_completed'"));
    }

    [Fact]
    public async Task ClinicRuntimeRoleIsDeniedUpdateAndDeleteOnBootstrapStateSingleton()
    {
        await TruncateAccessTablesAsync();
        await BootstrapAndLoginOnceAsync();
        await using var conn = new NpgsqlConnection(_runtimeConnectionString);
        await conn.OpenAsync();
        var updEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "UPDATE access.bootstrap_state SET completed_utc = NOW();"));
        var delEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "DELETE FROM access.bootstrap_state;"));
        Assert.Equal("42501", updEx.SqlState);
        Assert.Equal("42501", delEx.SqlState);
    }

    [Fact]
    public async Task TotpReplayProtectionAndPersistentKeyRingSurviveRestartInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (boot, usedCode) = await BootstrapAndLoginOnceAsync();
        using var restartedProvider = BuildRuntimeServiceProvider();
        var auth = restartedProvider.GetRequiredService<IAccessAuthenticationPort>();
        var replay = await auth.LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", usedCode, boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential), null, CancellationToken.None);
        Assert.False(replay.Succeeded);
        var nextCode = restartedProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(boot.Owner.TotpSecretBase32, DateTimeOffset.UtcNow.AddSeconds(30));
        var validAfterRestart = await auth.LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", nextCode, boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential), null, CancellationToken.None);
        Assert.True(validAfterRestart.Succeeded);
    }

    [Fact]
    public async Task ConcurrentRecoveryCodeUseAllowsExactlyOneWinnerInPostgres18()
    {
        await TruncateAccessTablesAsync();
        using var provider = BuildRuntimeServiceProvider();
        var boot = await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(new BootstrapOwnerRequest(BootstrapToken, "pg.conc", "PG", "StrongPass#2026", "pg-conc", "PG Conc", true), BootstrapToken, CancellationToken.None);
        var code = boot.Owner.RecoveryCodes.First();
        var t1 = LoginWithRecoveryInNewScopeAsync(boot.Owner.Username, code, boot.InitialDevice);
        var t2 = LoginWithRecoveryInNewScopeAsync(boot.Owner.Username, code, boot.InitialDevice);
        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r.Succeeded));
        Assert.Equal(1, results.Count(r => !r.Succeeded));
    }

    [Fact]
    public async Task StaleSecurityStampSessionIsRejectedAfterConcurrentDeactivationInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (boot, _) = await BootstrapAndLoginOnceAsync();
        using var provider = BuildRuntimeServiceProvider();
        var store = provider.GetRequiredService<IStaffAccountStore>();
        var sessions = provider.GetRequiredService<ISessionStore>();
        var staleStamp = (await store.FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!.SecurityStamp;
        await store.DeactivateAsync(boot.Owner.AccountId, Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var staleSession = new SessionRecord(Guid.NewGuid(), "stale-hash", boot.Owner.AccountId, staleStamp, boot.InitialDevice.DeviceId, 1, now, now, now.AddHours(12), null, now);
        Assert.False(await sessions.TryCreateIfAccountValidAsync(staleSession, CancellationToken.None));
    }

    [Fact]
    public async Task AtomicMfaResetRollsBackCompletelyOnInvalidRecoveryCodeConstraint()
    {
        await TruncateAccessTablesAsync();
        var (boot, sessionToken) = await BootstrapAndReturnSessionAsync();
        using var provider = BuildRuntimeServiceProvider();
        var store = provider.GetRequiredService<IStaffAccountStore>();
        var before = (await store.FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!;
        var invalidCode = new RecoveryCodeRecord(Guid.NewGuid(), Guid.NewGuid(), "bad-fk", null);
        await Assert.ThrowsAsync<PostgresException>(() =>
            store.ResetMfaAtomicAsync(boot.Owner.AccountId, "new-sec", "new-stamp", [invalidCode], DateTimeOffset.UtcNow, CancellationToken.None));
        await AssertRollbackPreservedAllMfaStateAsync(provider, boot, before, sessionToken);
    }

    [Fact]
    public async Task TotpConsumptionRejectsStaleSecurityStampAfterConcurrentMfaResetInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (boot, _) = await BootstrapAndLoginOnceAsync();
        using var provider = BuildRuntimeServiceProvider();
        var store = provider.GetRequiredService<IStaffAccountStore>();
        var staleStamp = (await store.FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!.SecurityStamp;
        await store.ResetMfaAtomicAsync(boot.Owner.AccountId, "new-protected", Guid.NewGuid().ToString("N"), [], DateTimeOffset.UtcNow, CancellationToken.None);
        var consumed = await store.TryConsumeTotpStepAsync(boot.Owner.AccountId, staleStamp, 99999999, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.False(consumed);
        Assert.Equal(-1L, (await store.FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!.LastTotpStep);
    }

    [Fact]
    public async Task ParallelFailedAttemptsTriggerLockoutThresholdInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (boot, _) = await BootstrapAndLoginOnceAsync();
        var tasks = Enumerable.Range(0, 5).Select(_ => RecordFailureInNewScopeAsync(boot.Owner.AccountId)).ToArray();
        await Task.WhenAll(tasks);
        using var provider = BuildRuntimeServiceProvider();
        var acct = (await provider.GetRequiredService<IStaffAccountStore>().FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!;
        Assert.Equal(5, acct.FailedLoginCount);
        Assert.NotNull(acct.LockoutEndUtc);
    }

    [Fact]
    public async Task StaleDeviceCredentialVersionWithNullRevocationIsRejectedAndNewCredentialAcceptedInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (boot, _) = await BootstrapAndLoginOnceAsync();
        using var provider = BuildRuntimeServiceProvider();
        await provider.GetRequiredService<IDeviceStore>().ReactivateWithNewCredentialAsync(boot.InitialDevice.DeviceId, Sha256Hex("new-cred-2026"), DateTimeOffset.UtcNow, CancellationToken.None);
        await InsertUnrevokedStaleDeviceVersionSessionAsync(boot.Owner.AccountId, boot.InitialDevice.DeviceId, "raw-stale-ver-token");
        var auth = provider.GetRequiredService<IAccessAuthenticationPort>();
        Assert.Equal("device_credential_rotated", (await auth.ValidateSessionAsync("raw-stale-ver-token", CancellationToken.None)).FailureReason);
        var nextCode = provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(boot.Owner.TotpSecretBase32, DateTimeOffset.UtcNow.AddSeconds(30));
        Assert.Equal("device_untrusted", (await auth.LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", nextCode, boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential), null, CancellationToken.None)).ErrorCode);
        Assert.True((await auth.LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", nextCode, boot.InitialDevice.DeviceId, "new-cred-2026"), null, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task RevokeByIdPreservesOriginalRevocationTimestampInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (_, sessionToken) = await BootstrapAndReturnSessionAsync();
        using var provider = BuildRuntimeServiceProvider();
        var sessions = provider.GetRequiredService<ISessionStore>();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sessionToken)));
        var s = (await sessions.FindByTokenHashAsync(hash, CancellationToken.None))!;
        var firstRevoke = new DateTimeOffset(2026, 12, 23, 15, 0, 0, TimeSpan.Zero);
        await sessions.RevokeByIdAsync(s.SessionId, firstRevoke, CancellationToken.None);
        await sessions.RevokeByIdAsync(s.SessionId, firstRevoke.AddHours(2), CancellationToken.None);
        Assert.Equal(firstRevoke, (await sessions.FindByTokenHashAsync(hash, CancellationToken.None))!.RevokedUtc);
    }

    [Fact]
    public async Task CleanDatabaseEndToEndHttpWorkflowRequiresZeroInternalServiceCalls()
    {
        await TruncateAccessTablesAsync();
        await using var factory = CreatePostgresApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var boot = await BootstrapViaHttpAsync(client);
        await LoginViaHttpAsync(factory, client, boot.Owner, boot.InitialDevice);
        var auditResp = await client.GetAsync("/api/v1/access/activity?limit=20");
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var entries = await auditResp.Content.ReadFromJsonAsync<ActivityAuditEntry[]>();
        Assert.Contains(entries!, e => e.Action == "account.bootstrap_owner" && e.Outcome == "allowed");
    }

    private async Task<bool> TryBootstrapInNewScopeAsync(string username, string deviceId)
    {
        using var provider = BuildRuntimeServiceProvider();
        try
        {
            await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(
                new BootstrapOwnerRequest(BootstrapToken, username, username, "StrongPass#2026", deviceId, deviceId, true),
                BootstrapToken, CancellationToken.None);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    private async Task<(BootstrapCompletedDto Boot, string UsedCode)> BootstrapAndLoginOnceAsync()
    {
        using var provider = BuildRuntimeServiceProvider();
        var boot = await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(
            new BootstrapOwnerRequest(BootstrapToken, "pg.restart", "PG", "StrongPass#2026", "pg-desk-01", "PG Desk", true),
            BootstrapToken, CancellationToken.None);
        var code = provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(boot.Owner.TotpSecretBase32, provider.GetRequiredService<IClinicClock>().UtcNow);
        var login = await provider.GetRequiredService<IAccessAuthenticationPort>().LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", code, boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential), null, CancellationToken.None);
        Assert.True(login.Succeeded);
        return (boot, code);
    }

    private async Task<(BootstrapCompletedDto Boot, string SessionToken)> BootstrapAndReturnSessionAsync()
    {
        using var provider = BuildRuntimeServiceProvider();
        var boot = await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(
            new BootstrapOwnerRequest(BootstrapToken, "pg.rb", "PG", "StrongPass#2026", "pg-rb-01", "PG RB", true),
            BootstrapToken, CancellationToken.None);
        var code = provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(boot.Owner.TotpSecretBase32, provider.GetRequiredService<IClinicClock>().UtcNow);
        var login = await provider.GetRequiredService<IAccessAuthenticationPort>().LoginAsync(new LoginRequest(boot.Owner.Username, "StrongPass#2026", code, boot.InitialDevice.DeviceId, boot.InitialDevice.DeviceCredential), null, CancellationToken.None);
        Assert.True(login.Succeeded);
        return (boot, login.SessionToken!);
    }

    private static async Task AssertRollbackPreservedAllMfaStateAsync(
        ServiceProvider provider, BootstrapCompletedDto boot, StaffAccountRecord before, string sessionToken)
    {
        var after = (await provider.GetRequiredService<IStaffAccountStore>().FindByIdAsync(boot.Owner.AccountId, CancellationToken.None))!;
        Assert.Equal(before.SecurityStamp, after.SecurityStamp);
        Assert.Equal(before.TotpSecretProtected, after.TotpSecretProtected);
        Assert.Equal(before.LastTotpStep, after.LastTotpStep);
        Assert.True((await provider.GetRequiredService<IAccessAuthenticationPort>().ValidateSessionAsync(sessionToken, CancellationToken.None)).IsValid);
        var recHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(boot.Owner.RecoveryCodes.First())));
        Assert.True(await provider.GetRequiredService<IStaffAccountStore>().TryConsumeRecoveryCodeAsync(boot.Owner.AccountId, recHash, DateTimeOffset.UtcNow, CancellationToken.None));
    }

    private async Task RecordFailureInNewScopeAsync(Guid accountId)
    {
        using var provider = BuildRuntimeServiceProvider();
        await provider.GetRequiredService<IStaffAccountStore>().RecordFailedAttemptAsync(accountId, 5, DateTimeOffset.UtcNow.AddMinutes(15), CancellationToken.None);
    }

    private const string InsertStaleSessionSql =
        "INSERT INTO access.session (session_id, token_hash, account_id, account_security_stamp, device_id, device_credential_version, issued_utc, last_seen_utc, expires_utc, revoked_utc, mfa_verified_utc) VALUES (@id, @h, @a, @s, @d, 1, NOW(), NOW(), NOW() + interval '12 hours', NULL, NOW());";

    private async Task InsertUnrevokedStaleDeviceVersionSessionAsync(Guid accountId, string deviceId, string rawToken)
    {
        var stamp = (await BuildRuntimeServiceProvider().GetRequiredService<IStaffAccountStore>().FindByIdAsync(accountId, CancellationToken.None))!.SecurityStamp;
        await using var conn = new NpgsqlConnection(_runtimeConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(InsertStaleSessionSql, conn);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("h", Sha256Hex(rawToken));
        cmd.Parameters.AddWithValue("a", accountId);
        cmd.Parameters.AddWithValue("s", stamp);
        cmd.Parameters.AddWithValue("d", deviceId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string Sha256Hex(string raw) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));

    private async Task<long> CountRowsAsync(string table)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {table};", conn);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<LoginResultDto> LoginWithRecoveryInNewScopeAsync(string username, string code, DeviceEnrollmentDto device)
    {
        using var provider = BuildRuntimeServiceProvider();
        return await provider.GetRequiredService<IAccessAuthenticationPort>()
            .LoginAsync(new LoginRequest(username, "StrongPass#2026", code, device.DeviceId, device.DeviceCredential, IsRecoveryCode: true), null, CancellationToken.None);
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreatePostgresApiFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("ConnectionStrings:ClinicDb", _runtimeConnectionString);
            b.UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken);
            b.UseSetting("JANAKI_DATA_PROTECTION_KEYS_DIR", _dpKeysDir);
        });

    private static async Task<BootstrapCompletedDto> BootstrapViaHttpAsync(HttpClient client)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, "pg.http.owner", "PG Owner", "StrongPass#2026", "pg-http-01", "PG HTTP PC", true);
        var resp = await PostWithCsrfAsync(client, "/api/v1/auth/bootstrap-owner", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<BootstrapCompletedDto>())!;
    }

    private static async Task LoginViaHttpAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, CreatedStaffAccountDto staff, DeviceEnrollmentDto device)
    {
        using var scope = factory.Services.CreateScope();
        var code = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(staff.TotpSecretBase32, scope.ServiceProvider.GetRequiredService<IClinicClock>().UtcNow);
        var resp = await PostWithCsrfAsync(client, "/api/v1/auth/login", new LoginRequest(staff.Username, "StrongPass#2026", code, device.DeviceId, device.DeviceCredential));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string url, object body)
    {
        var csrf = await client.GetAsync("/api/v1/auth/csrf");
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(req);
    }

    private ServiceProvider BuildRuntimeServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(_runtimeConnectionString, false, _dpKeysDir);
        services.AddAccessModule();
        return services.BuildServiceProvider();
    }

    private Task TruncateAccessTablesAsync() =>
        ExecuteAsMigratorAsync("TRUNCATE TABLE access.bootstrap_state, access.session, access.recovery_code, access.staff_role, access.staff_account, access.registered_device, access.activity CASCADE;");

    private async Task ExecuteAsMigratorAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await ExecuteAsync(conn, sql);
    }

    private static async Task ExecuteAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private string BuildRuntimeConnectionString() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Username = "janaki_clinic_app",
            Password = "synthetic-clinic-app-pw"
        }.ConnectionString;

    private const string CreateRuntimeRoleSql = """
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                CREATE ROLE janaki_clinic_app LOGIN PASSWORD 'synthetic-clinic-app-pw';
            END IF;
        END $$;
        GRANT CONNECT ON DATABASE janaki_clinic TO janaki_clinic_app;
        """;
}
