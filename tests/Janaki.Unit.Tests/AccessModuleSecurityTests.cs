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
    public MutableTestClock Clock { get; } = new(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
    public IAccessAuthenticationPort Auth { get; }
    public IStaffAccountManagementPort Accounts { get; }
    public IDeviceRegistryPort Devices { get; }
    public IActivityAuditPort Audit { get; }
    public IAuthorizationPort Authorization { get; }
    public ITotpCodeProvider Totp { get; }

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

    private static ServiceProvider BuildProvider(IClinicClock clock)
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure();
        services.AddAccessModule();
        services.AddSingleton(clock);
        return services.BuildServiceProvider();
    }

    public async Task<CreatedStaffAccountDto> SeedStaffAsync(string username, params ClinicRole[] roles)
    {
        await Devices.RegisterDeviceAsync(null, new RegisterDeviceRequest("desk-01", "Reception PC", true), CancellationToken.None);
        return await Accounts.CreateAccountAsync(
            null,
            new CreateStaffAccountRequest(username, username, "StrongPass#2026", roles),
            CancellationToken.None);
    }

    public Task<LoginResultDto> LoginWithFreshTotpAsync(CreatedStaffAccountDto staff, string? priorToken = null)
    {
        var code = Totp.GenerateCode(staff.TotpSecretBase32, Clock.UtcNow);
        var req = new LoginRequest(staff.Username, "StrongPass#2026", code, "desk-01");
        return Auth.LoginAsync(req, priorToken, CancellationToken.None);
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
        Assert.DoesNotContain(ClinicPermissions.AccessAccountsManage, perms);
    }

    [Fact]
    public async Task PasswordPolicyRejectsShortWeakAndBreachedPasswords()
    {
        var ctx = new AccessTestContext();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(null, new CreateStaffAccountRequest("u1", "U1", "Short1!", [ClinicRole.Dentist]), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(null, new CreateStaffAccountRequest("u2", "U2", "alllowercasepassword", [ClinicRole.Dentist]), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.CreateAccountAsync(null, new CreateStaffAccountRequest("u3", "U3", "Password12345!", [ClinicRole.Dentist]), CancellationToken.None));
    }

    [Fact]
    public async Task TotpValidatesCurrentCodeAndRejectsReplayOrInvalidCode()
    {
        var ctx = new AccessTestContext();
        var staff = await ctx.SeedStaffAsync("dr.sita", ClinicRole.Dentist);
        var code = ctx.Totp.GenerateCode(staff.TotpSecretBase32, ctx.Clock.UtcNow);
        var first = await ctx.Auth.LoginAsync(new LoginRequest("dr.sita", "StrongPass#2026", code, "desk-01"), null, CancellationToken.None);
        var replay = await ctx.Auth.LoginAsync(new LoginRequest("dr.sita", "StrongPass#2026", code, "desk-01"), null, CancellationToken.None);
        var wrong = await ctx.Auth.LoginAsync(new LoginRequest("dr.sita", "StrongPass#2026", "000000", "desk-01"), null, CancellationToken.None);
        Assert.True(first.Succeeded);
        Assert.False(replay.Succeeded);
        Assert.Equal("invalid_mfa", wrong.ErrorCode);
    }

    [Fact]
    public async Task SharedWorkstationRejectsRememberedMfaByDefault()
    {
        var ctx = new AccessTestContext();
        var staff = await ctx.SeedStaffAsync("dr.ram", ClinicRole.Dentist);
        var code = ctx.Totp.GenerateCode(staff.TotpSecretBase32, ctx.Clock.UtcNow);
        var req = new LoginRequest("dr.ram", "StrongPass#2026", code, "desk-01", RememberMfa: true);
        var res = await ctx.Auth.LoginAsync(req, null, CancellationToken.None);
        Assert.False(res.Succeeded);
        Assert.Equal("remembered_mfa_forbidden", res.ErrorCode);
    }

    [Fact]
    public async Task RecoveryCodeIsSingleUseAndRejectedOnSecondUse()
    {
        var ctx = new AccessTestContext();
        var staff = await ctx.SeedStaffAsync("owner.maya", ClinicRole.Owner);
        var code = staff.RecoveryCodes.First();
        var req = new LoginRequest("owner.maya", "StrongPass#2026", code, "desk-01", IsRecoveryCode: true);
        var first = await ctx.Auth.LoginAsync(req, null, CancellationToken.None);
        var second = await ctx.Auth.LoginAsync(req, null, CancellationToken.None);
        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal("invalid_mfa", second.ErrorCode);
    }

    [Fact]
    public async Task FailedPasswordAttemptsLockOutAccountAfterFiveFailures()
    {
        var ctx = new AccessTestContext();
        var staff = await ctx.SeedStaffAsync("rec.hari", ClinicRole.Receptionist);
        var code = ctx.Totp.GenerateCode(staff.TotpSecretBase32, ctx.Clock.UtcNow);
        LoginResultDto? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await ctx.Auth.LoginAsync(new LoginRequest("rec.hari", "WrongPass#999", code, "desk-01"), null, CancellationToken.None);
        }
        Assert.Equal("account_locked", last!.ErrorCode);
        var lockedRetry = await ctx.LoginWithFreshTotpAsync(staff);
        Assert.Equal("account_locked", lockedRetry.ErrorCode);
    }

    [Fact]
    public async Task SessionExpiresAfterIdleTimeoutAndAbsoluteTwelveHourLimit()
    {
        var ctx = new AccessTestContext();
        var staff = await ctx.SeedStaffAsync("dr.idle", ClinicRole.Dentist);
        var login = await ctx.LoginWithFreshTotpAsync(staff);
        ctx.Clock.Advance(TimeSpan.FromMinutes(10));
        var idleCheck = await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None);
        Assert.Equal("session_idle_expired", idleCheck.FailureReason);
        var login2 = await ctx.LoginWithFreshTotpAsync(staff);
        ctx.Clock.Advance(TimeSpan.FromHours(12));
        var absCheck = await ctx.Auth.ValidateSessionAsync(login2.SessionToken!, CancellationToken.None);
        Assert.Equal("session_expired", absCheck.FailureReason);
    }

    [Fact]
    public async Task AccountDeactivationAndRoleChangeImmediatelyRevokeActiveSessions()
    {
        var ctx = new AccessTestContext();
        var admin = await ctx.SeedStaffAsync("admin.one", ClinicRole.Administrator);
        var staff = await ctx.SeedStaffAsync("dr.target", ClinicRole.Dentist);
        var session = await ctx.LoginWithFreshTotpAsync(staff);
        var stepUp = ctx.Totp.GenerateCode(admin.TotpSecretBase32, ctx.Clock.UtcNow);
        await ctx.Accounts.UpdateRolesAsync(admin.AccountId, staff.AccountId, [ClinicRole.Receptionist], stepUp, CancellationToken.None);
        Assert.False((await ctx.Auth.ValidateSessionAsync(session.SessionToken!, CancellationToken.None)).IsValid);
        await ctx.Accounts.DeactivateAccountAsync(admin.AccountId, staff.AccountId, CancellationToken.None);
        Assert.False((await ctx.Accounts.GetAccountSummaryAsync(staff.AccountId, CancellationToken.None))!.IsActive);
    }

    [Fact]
    public async Task RoleUpdateRequiresValidStepUpMfa()
    {
        var ctx = new AccessTestContext();
        var admin = await ctx.SeedStaffAsync("admin.two", ClinicRole.Administrator);
        var staff = await ctx.SeedStaffAsync("asst.one", ClinicRole.DentalAssistant);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ctx.Accounts.UpdateRolesAsync(admin.AccountId, staff.AccountId, [ClinicRole.Dentist], "999999", CancellationToken.None));
    }

    [Fact]
    public async Task AdminMfaResetRotatesSecretAndRevokesPriorSessions()
    {
        var ctx = new AccessTestContext();
        var admin = await ctx.SeedStaffAsync("admin.mfa", ClinicRole.Administrator);
        var staff = await ctx.SeedStaffAsync("dr.lostmfa", ClinicRole.Dentist);
        var login = await ctx.LoginWithFreshTotpAsync(staff);
        var reset = await ctx.Accounts.ResetMfaAsync(admin.AccountId, staff.AccountId, CancellationToken.None);
        Assert.NotEqual(staff.TotpSecretBase32, reset.TotpSecretBase32);
        Assert.Equal(6, reset.RecoveryCodes.Count);
        Assert.False((await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None)).IsValid);
    }

    [Fact]
    public async Task BlockingSharedDeviceImmediatelyRevokesAllDeviceSessions()
    {
        var ctx = new AccessTestContext();
        var admin = await ctx.SeedStaffAsync("admin.dev", ClinicRole.Administrator);
        var staff = await ctx.SeedStaffAsync("dr.dev", ClinicRole.Dentist);
        var login = await ctx.LoginWithFreshTotpAsync(staff);
        await ctx.Devices.BlockDeviceAsync(admin.AccountId, "desk-01", CancellationToken.None);
        var validation = await ctx.Auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None);
        Assert.False(validation.IsValid);
        var recentAudit = await ctx.Audit.GetRecentAsync(10, CancellationToken.None);
        Assert.Contains(recentAudit, a => a.Action == "device.block" && a.ResourceId == "desk-01");
    }

    [Fact]
    public async Task FailedAccountSwitchRevokesPriorAuthenticatedSession()
    {
        var ctx = new AccessTestContext();
        var dentist = await ctx.SeedStaffAsync("dr.switch", ClinicRole.Dentist);
        var dentistLogin = await ctx.LoginWithFreshTotpAsync(dentist);
        var badReq = new LoginRequest("unknown.user", "WrongPass#123", "123456", "desk-01");
        var failedSwitch = await ctx.Auth.LoginAsync(badReq, dentistLogin.SessionToken, CancellationToken.None);
        Assert.False(failedSwitch.Succeeded);
        var priorAfterFailure = await ctx.Auth.ValidateSessionAsync(dentistLogin.SessionToken!, CancellationToken.None);
        Assert.Equal("session_revoked", priorAfterFailure.FailureReason);
    }
}
