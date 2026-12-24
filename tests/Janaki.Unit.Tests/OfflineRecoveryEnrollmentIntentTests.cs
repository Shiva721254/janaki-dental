using Janaki.Contracts;
using Janaki.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class OfflineRecoveryEnrollmentIntentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task IntentServiceDerivesIdentityFromValidatedServerSessionAndAuditsCreation()
    {
        using var harness = new IntentHarness();
        var result = await harness.Service.CreateAsync("synthetic-session", "reception_schedule", CancellationToken.None);
        Assert.True(result.Created);
        Assert.Equal(result.IntentId, harness.Store.Binding!.RecordId);
        Assert.Equal(harness.Auth.Session.AccountId, harness.Store.Binding.AccountId);
        Assert.Equal(harness.Auth.Session.DeviceId, harness.Store.Binding.DeviceId);
        Assert.Equal(harness.Auth.Session, harness.Store.Session);
        Assert.Equal("created", Assert.Single(harness.Audit.Outcomes).Outcome);
    }

    [Theory]
    [InlineData("clinical", -1, true)]
    [InlineData("reception_schedule", -5, true)]
    [InlineData("reception_schedule", -1, false)]
    public async Task IntentServiceDeniesInvalidEligibilityWithoutCallingStore(string partition, int mfaMinutes, bool validSession)
    {
        using var harness = new IntentHarness();
        harness.Auth.Session = harness.Auth.Session with { IsValid = validSession, MfaVerifiedUtc = Now.AddMinutes(mfaMinutes) };
        var result = await harness.Service.CreateAsync("synthetic-session", partition, CancellationToken.None);
        Assert.Equal(new(false, null), result);
        Assert.Null(harness.Store.Binding);
        Assert.Equal("denied", Assert.Single(harness.Audit.Outcomes).Outcome);
    }

    [Fact]
    public async Task IntentServiceDeniesStoreConflictWithoutReturningAnIntentId()
    {
        using var harness = new IntentHarness();
        harness.Store.ShouldCreate = false;
        Assert.Equal(new(false, null), await harness.Service.CreateAsync("synthetic-session", "reception_schedule", CancellationToken.None));
        Assert.Equal("denied", Assert.Single(harness.Audit.Outcomes).Outcome);
    }

    [Fact]
    public async Task IntentServiceDoesNotReturnSuccessIfAuditThrows()
    {
        using var harness = new IntentHarness();
        harness.Audit.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Service.CreateAsync("synthetic-session", "reception_schedule", CancellationToken.None));
        Assert.NotNull(harness.Store.Binding);
    }

    // Inline test transaction checks orchestration only; real rollback requires PG18 integration.
    private sealed class IntentHarness : IDisposable
    {
        private readonly ServiceProvider _provider;
        public IntentAuth Auth { get; } = new();
        public IntentStore Store { get; } = new();
        public IntentAudit Audit { get; } = new();
        public IOfflineRecoveryEnrollmentIntentService Service { get; }

        public IntentHarness()
        {
            var services = new ServiceCollection();
            services.AddAccessModule();
            services.AddSingleton<IAccessAuthenticationPort>(Auth);
            services.AddSingleton<IOfflineRecoveryEnrollmentIntentStore>(Store);
            services.AddSingleton<IActivityAuditPort>(Audit);
            services.AddSingleton<IClinicClock>(new IntentClock());
            services.AddSingleton<IClinicTransactionScope>(new InlineTransaction());
            _provider = services.BuildServiceProvider();
            Service = _provider.GetRequiredService<IOfflineRecoveryEnrollmentIntentService>();
        }

        public void Dispose() => _provider.Dispose();
    }

    private sealed class IntentAuth : IAccessAuthenticationPort
    {
        public SessionValidationResult Session { get; set; } = new(true, null, Guid.NewGuid(), Guid.NewGuid(), "desk-01",
            [ClinicRole.Receptionist], [ClinicPermissions.AppointmentsRead], Now.AddMinutes(-1));

        public Task<SessionValidationResult> ValidateSessionAsync(string sessionToken, CancellationToken cancellationToken) => Task.FromResult(Session);

        public Task<LoginResultDto> LoginAsync(LoginRequest request, string? existingSessionToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> VerifyStepUpMfaAsync(Guid accountId, string mfaCode, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class IntentStore : IOfflineRecoveryEnrollmentIntentStore
    {
        public OfflineRecoveryBinding? Binding { get; private set; }
        public SessionValidationResult? Session { get; private set; }
        public bool ShouldCreate { get; set; } = true;

        public Task<bool> TryCreateAsync(OfflineRecoveryBinding binding, SessionValidationResult verifiedSession, CancellationToken ct)
        {
            Binding = binding;
            Session = verifiedSession;
            return Task.FromResult(ShouldCreate);
        }

        public Task<OfflineRecoveryEnrollmentIntent?> FindAsync(Guid intentId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class IntentAudit : IActivityAuditPort
    {
        public List<ActivityAuditEntry> Outcomes { get; } = [];
        public bool Fail { get; set; }

        public Task RecordAsync(Guid? actorAccountId, string action, string resourceType, string resourceId, string outcome, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("Synthetic audit failure.");
            Outcomes.Add(new(Guid.NewGuid(), Now, actorAccountId, actorAccountId, action, resourceType, resourceId, outcome));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class IntentClock : IClinicClock
    {
        public DateTimeOffset UtcNow => Now;
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }

    private sealed class InlineTransaction : IClinicTransactionScope
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => operation(cancellationToken);
    }
}
