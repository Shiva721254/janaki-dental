using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

internal sealed class MutableTestClock(DateTimeOffset startUtc) : IClinicClock
{
    public DateTimeOffset UtcNow { get; private set; } = startUtc;

    public string ClinicTimeZoneId => "Asia/Kathmandu";

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);

    public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
}

internal sealed class AccessTestContext
{
    public const string BootstrapToken = "bootstrap-secret-token-2026";
    public MutableTestClock Clock { get; } = new(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
    public IAccessAuthenticationPort Auth { get; }
    public IStaffAccountManagementPort Accounts { get; }
    public IDeviceRegistryPort Devices { get; }
    public IActivityAuditPort Audit { get; }
    public IAuthorizationPort Authorization { get; }
    public ITotpCodeProvider Totp { get; }
    public string DeviceId { get; private set; } = "desk-01";
    public string DeviceCredential { get; private set; } = string.Empty;

    public AccessTestContext()
    {
        var provider = BuildProvider(Clock);
        Auth = provider.GetRequiredService<IAccessAuthenticationPort>();
        Accounts = provider.GetRequiredService<IStaffAccountManagementPort>();
        Devices = provider.GetRequiredService<IDeviceRegistryPort>();
        Audit = provider.GetRequiredService<IActivityAuditPort>();
        Authorization = provider.GetRequiredService<IAuthorizationPort>();
        Totp = provider.GetRequiredService<ITotpCodeProvider>();
    }

    public async Task<CreatedStaffAccountDto> BootstrapOwnerAndDeviceAsync(string username = "owner.root")
    {
        var res = await Accounts.BootstrapInitialOwnerAsync(
            new BootstrapOwnerRequest(BootstrapToken, username, username, "StrongPass#2026", "desk-01", "Reception PC", true),
            BootstrapToken,
            CancellationToken.None);
        DeviceId = res.InitialDevice.DeviceId;
        DeviceCredential = res.InitialDevice.DeviceCredential;
        return res.Owner;
    }

    public async Task<CreatedStaffAccountDto> CreateStaffByOwnerAsync(
        CreatedStaffAccountDto owner, string username, params ClinicRole[] roles)
    {
        var code = NextTotp(owner);
        var req = new CreateStaffAccountRequest(username, username, "StrongPass#2026", roles, code);
        return await Accounts.CreateAccountAsync(owner.AccountId, req, CancellationToken.None);
    }

    public Task<LoginResultDto> LoginWithFreshTotpAsync(CreatedStaffAccountDto staff, string? priorToken = null)
    {
        var req = new LoginRequest(staff.Username, "StrongPass#2026", NextTotp(staff), DeviceId, DeviceCredential);
        return Auth.LoginAsync(req, priorToken, CancellationToken.None);
    }

    public string NextTotp(CreatedStaffAccountDto staff)
    {
        Clock.Advance(TimeSpan.FromSeconds(35));
        return Totp.GenerateCode(staff.TotpSecretBase32, Clock.UtcNow);
    }

    private static ServiceProvider BuildProvider(IClinicClock clock)
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(allowInMemoryFallback: true);
        services.AddAccessModule();
        services.AddSingleton(clock);
        return services.BuildServiceProvider();
    }
}

public sealed class AccessModuleSecurityTests
{
    [Fact]
    public void ProvisionalPermissionMatrixEnforcesLeastPrivilegeAcrossAllFiveRoles()
    {
        var ctx = new AccessTestContext();
        Assert.False(ctx.Authorization.HasPermission([ClinicRole.Receptionist], ClinicPermissions.ClinicalRead));
        Assert.False(ctx.Authorization.HasPermission([ClinicRole.DentalAssistant], ClinicPermissions.ClinicalWrite));
        Assert.False(ctx.Authorization.HasPermission([ClinicRole.Dentist], ClinicPermissions.AccessAccountsManage));
        Assert.False(ctx.Authorization.HasPermission([ClinicRole.Administrator], ClinicPermissions.ExportFull));
        Assert.True(ctx.Authorization.HasPermission([ClinicRole.Owner], ClinicPermissions.ExportFull));
        Assert.False(ctx.Authorization.HasPermission([ClinicRole.Owner], ClinicPermissions.ClinicalRead));
    }

    [Fact]
    public void MultiRoleStaffAccountReceivesUnionOfProvisionalPermissions()
    {
        var ctx = new AccessTestContext();
        var perms = ctx.Authorization.ResolvePermissions([ClinicRole.Owner, ClinicRole.Dentist]);
        Assert.Contains(ClinicPermissions.ClinicalWrite, perms);
        Assert.Contains(ClinicPermissions.ExportFull, perms);
        Assert.Contains(ClinicPermissions.AccessAccountsManage, perms);
    }

    [Fact]
    public async Task BootstrapRequiresConfiguredTokenEnrollsInitialDeviceAndRunsOnlyOnce()
    {
        var ctx = new AccessTestContext();
        var badReq = new BootstrapOwnerRequest("wrong", "owner.1", "Owner", "StrongPass#2026");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.BootstrapInitialOwnerAsync(badReq, AccessTestContext.BootstrapToken, CancellationToken.None));
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        Assert.False(string.IsNullOrWhiteSpace(ctx.DeviceCredential));
        Assert.Contains("algorithm=SHA256", owner.OtpAuthUri, StringComparison.Ordinal);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.BootstrapInitialOwnerAsync(new BootstrapOwnerRequest(AccessTestContext.BootstrapToken, "owner.2", "O2", "StrongPass#2026"), AccessTestContext.BootstrapToken, CancellationToken.None));
    }

    [Fact]
    public async Task AdministratorCannotSelfPromoteCreateOwnerOrResetOwnerMfa()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var admin = await ctx.CreateStaffByOwnerAsync(owner, "admin.1", ClinicRole.Administrator);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.UpdateRolesAsync(admin.AccountId, admin.AccountId, [ClinicRole.Owner], ctx.NextTotp(admin), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.CreateAccountAsync(admin.AccountId, new CreateStaffAccountRequest("evil.owner", "Evil", "StrongPass#2026", [ClinicRole.Owner], ctx.NextTotp(admin)), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.ResetMfaAsync(admin.AccountId, owner.AccountId, ctx.NextTotp(admin), CancellationToken.None));
    }

    [Fact]
    public async Task PasswordPolicyRejectsShortWeakAndBreachedPasswords()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(owner.AccountId, new CreateStaffAccountRequest("u1", "U1", "Short1!", [ClinicRole.Dentist], ctx.NextTotp(owner)), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(owner.AccountId, new CreateStaffAccountRequest("u2", "U2", "alllowercasepassword", [ClinicRole.Dentist], ctx.NextTotp(owner)), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(owner.AccountId, new CreateStaffAccountRequest("u3", "U3", "Password12345!", [ClinicRole.Dentist], ctx.NextTotp(owner)), CancellationToken.None));
    }

    [Fact]
    public async Task FailedPasswordAttemptsLockOutAccountAfterFiveFailures()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        LoginResultDto? last = null;
        for (var i = 0; i < 5; i++)
            last = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "WrongPass#999", ctx.NextTotp(owner), ctx.DeviceId, ctx.DeviceCredential), null, CancellationToken.None);
        Assert.Equal("account_locked", last!.ErrorCode);
        Assert.Equal("account_locked", (await ctx.LoginWithFreshTotpAsync(owner)).ErrorCode);
    }

    [Fact]
    public async Task StepUpMfaEnforcesRateLimitLockoutAfterFiveInvalidAttempts()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        for (var i = 0; i < 5; i++)
            Assert.False(await ctx.Auth.VerifyStepUpMfaAsync(owner.AccountId, "000000", CancellationToken.None));
        Assert.False(await ctx.Auth.VerifyStepUpMfaAsync(owner.AccountId, ctx.NextTotp(owner), CancellationToken.None));
    }

    [Fact]
    public async Task TotpRejectsReplayAndLocksOutAfterFiveInvalidMfaAttempts()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var code = ctx.NextTotp(owner);
        var first = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", code, ctx.DeviceId, ctx.DeviceCredential), null, CancellationToken.None);
        var replay = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", code, ctx.DeviceId, ctx.DeviceCredential), null, CancellationToken.None);
        Assert.True(first.Succeeded);
        Assert.False(replay.Succeeded);
        LoginResultDto? last = null;
        for (var i = 0; i < 4; i++) last = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", "000000", ctx.DeviceId, ctx.DeviceCredential), null, CancellationToken.None);
        Assert.Equal("account_locked", last!.ErrorCode);
    }

    [Fact]
    public async Task SharedWorkstationRejectsRememberedMfaAndImpersonatedDevices()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var badDev = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", ctx.NextTotp(owner), ctx.DeviceId, "fake-cred"), null, CancellationToken.None);
        Assert.Equal("device_untrusted", badDev.ErrorCode);
        var remember = await ctx.Auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", ctx.NextTotp(owner), ctx.DeviceId, ctx.DeviceCredential, RememberMfa: true), null, CancellationToken.None);
        Assert.Equal("remembered_mfa_forbidden", remember.ErrorCode);
    }

    [Fact]
    public async Task RecoveryCodeIsSingleUseAndInvalidatedAfterMfaReset()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var staff = await ctx.CreateStaffByOwnerAsync(owner, "dr.rec", ClinicRole.Dentist);
        var oldCode = staff.RecoveryCodes.First();
        var reset = await ctx.Accounts.ResetMfaAsync(owner.AccountId, staff.AccountId, ctx.NextTotp(owner), CancellationToken.None);
        var staleRecovery = await ctx.Auth.LoginAsync(new LoginRequest(staff.Username, "StrongPass#2026", oldCode, ctx.DeviceId, ctx.DeviceCredential, IsRecoveryCode: true), null, CancellationToken.None);
        Assert.Equal("invalid_mfa", staleRecovery.ErrorCode);
        var newCode = reset.RecoveryCodes.First();
        Assert.True((await ctx.Auth.LoginAsync(new LoginRequest(staff.Username, "StrongPass#2026", newCode, ctx.DeviceId, ctx.DeviceCredential, IsRecoveryCode: true), null, CancellationToken.None)).Succeeded);
        Assert.False((await ctx.Auth.LoginAsync(new LoginRequest(staff.Username, "StrongPass#2026", newCode, ctx.DeviceId, ctx.DeviceCredential, IsRecoveryCode: true), null, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task AccountDeactivationAndRoleChangeImmediatelyRevokeActiveSessions()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var staff = await ctx.CreateStaffByOwnerAsync(owner, "dr.target", ClinicRole.Dentist);
        var session = await ctx.LoginWithFreshTotpAsync(staff);
        await ctx.Accounts.UpdateRolesAsync(owner.AccountId, staff.AccountId, [ClinicRole.Receptionist], ctx.NextTotp(owner), CancellationToken.None);
        Assert.False((await ctx.Auth.ValidateSessionAsync(session.SessionToken!, CancellationToken.None)).IsValid);
        await ctx.Accounts.DeactivateAccountAsync(owner.AccountId, staff.AccountId, ctx.NextTotp(owner), CancellationToken.None);
        Assert.False((await ctx.Accounts.GetAccountSummaryAsync(staff.AccountId, CancellationToken.None))!.IsActive);
    }

    [Fact]
    public async Task SessionExpiresAfterIdleTimeoutAndAbsoluteTwelveHourLimit()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var login = await ctx.LoginWithFreshTotpAsync(owner);
        ctx.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("session_idle_expired", (await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None)).FailureReason);
        var login2 = await ctx.LoginWithFreshTotpAsync(owner);
        ctx.Clock.Advance(TimeSpan.FromHours(12));
        Assert.Equal("session_expired", (await ctx.Auth.ValidateSessionAsync(login2.SessionToken!, CancellationToken.None)).FailureReason);
    }

    [Fact]
    public async Task PasswordChangeAndAdminResetRevokeSessionsAndRequireStepUpMfa()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var staff = await ctx.CreateStaffByOwnerAsync(owner, "dr.pw", ClinicRole.Dentist);
        var session = await ctx.LoginWithFreshTotpAsync(staff);
        await ctx.Accounts.ChangePasswordAsync(staff.AccountId, "StrongPass#2026", "NewStrong#2027!", ctx.NextTotp(staff), CancellationToken.None);
        Assert.False((await ctx.Auth.ValidateSessionAsync(session.SessionToken!, CancellationToken.None)).IsValid);
        await ctx.Accounts.AdminResetPasswordAsync(owner.AccountId, staff.AccountId, "ResetPass#2028!", ctx.NextTotp(owner), CancellationToken.None);
        var relogin = await ctx.Auth.LoginAsync(new LoginRequest(staff.Username, "ResetPass#2028!", ctx.NextTotp(staff), ctx.DeviceId, ctx.DeviceCredential), null, CancellationToken.None);
        Assert.True(relogin.Succeeded);
    }

    [Fact]
    public async Task DeviceEnrollmentRequiresStepUpMfaAndReactivationInvalidatesStaleSessions()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var session = await ctx.LoginWithFreshTotpAsync(owner);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Devices.RegisterDeviceAsync(owner.AccountId, new RegisterDeviceRequest("desk-02", "Desk 2", true, "000000"), CancellationToken.None));
        await ctx.Devices.BlockDeviceAsync(owner.AccountId, ctx.DeviceId, CancellationToken.None);
        var reactivated = await ctx.Devices.ReactivateDeviceAsync(owner.AccountId, ctx.DeviceId, ctx.NextTotp(owner), CancellationToken.None);
        Assert.NotEqual(ctx.DeviceCredential, reactivated.DeviceCredential);
        Assert.False((await ctx.Auth.ValidateSessionAsync(session.SessionToken!, CancellationToken.None)).IsValid);
    }

    [Fact]
    public async Task FailedAccountSwitchRevokesPriorAuthenticatedSession()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var login = await ctx.LoginWithFreshTotpAsync(owner);
        var badReq = new LoginRequest("unknown.user", "WrongPass#123", "123456", ctx.DeviceId, ctx.DeviceCredential);
        Assert.False((await ctx.Auth.LoginAsync(badReq, login.SessionToken, CancellationToken.None)).Succeeded);
        Assert.Equal("session_revoked", (await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None)).FailureReason);
    }

    [Fact]
    public async Task SecretBearingAccessRecordsRedactSensitiveFieldsInToString()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        var loginReq = new LoginRequest(owner.Username, "TopSecretPass#1", "654321", ctx.DeviceId, "DevSecret#99");
        var loginRes = await ctx.LoginWithFreshTotpAsync(owner);
        Assert.DoesNotContain("TopSecretPass#1", loginReq.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("DevSecret#99", loginReq.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(owner.TotpSecretBase32, owner.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(loginRes.SessionToken!, loginRes.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InMemoryStoresEnforceUsernameUniquenessAndAtomicSessionRevocation()
    {
        var ctx = new AccessTestContext();
        var owner = await ctx.BootstrapOwnerAndDeviceAsync();
        await ctx.CreateStaffByOwnerAsync(owner, "dup.user", ClinicRole.Dentist);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.CreateStaffByOwnerAsync(owner, "DUP.USER", ClinicRole.Receptionist));
        var login = await ctx.LoginWithFreshTotpAsync(owner);
        await ctx.Auth.LogoutAsync(login.SessionToken, CancellationToken.None);
        Assert.Equal("session_revoked", (await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None)).FailureReason);
    }
}
