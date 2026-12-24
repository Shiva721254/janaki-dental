using Janaki.Contracts;
using Janaki.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class OfflineRecoveryEligibilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly string Recipient = new('A', 64);
    private static readonly OfflineRecoveryBinding Binding = new(Guid.NewGuid(), 1, Guid.NewGuid(), "desk-01", "reception_schedule");
    private static readonly SessionValidationResult Session = new(true, null, Guid.NewGuid(), Binding.AccountId,
        Binding.DeviceId, [ClinicRole.Receptionist], [ClinicPermissions.AppointmentsRead], Now.AddMinutes(-1));
    private static readonly OfflineRecoveryEnrollment Enrollment = new(Binding, [ClinicRole.Receptionist], true);
    private static readonly OfflineRecoveryChallenge Challenge = new(Guid.NewGuid(), Binding, Session.SessionId!.Value,
        Session.MfaVerifiedUtc!.Value, Recipient, Now.AddSeconds(-30), Now.AddSeconds(90), false);

    [Fact]
    public void FreshMatchingSessionAndChallengeAreEligibleButDoNotReleaseAnyKey()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        Assert.True(policy.CanBeginEnrollment(Session, Binding, Now));
        Assert.False(policy.CanConsiderRelease(Session, Enrollment with { IsActive = false }, Challenge, Recipient, Now));
        Assert.True(policy.CanEnroll(Session, Enrollment, Now));
        Assert.True(policy.CanConsiderRelease(Session, Enrollment, Challenge, Recipient, Now));
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-301)]
    [InlineData(1)]
    public void StaleExactExpiryAndFutureMfaAreDenied(int seconds)
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        var session = Session with { MfaVerifiedUtc = Now.AddSeconds(seconds) };
        Assert.False(policy.CanEnroll(session, Enrollment, Now));
    }

    [Fact]
    public void SessionAndPrincipalChangesAreDenied()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        Assert.All(InvalidSessions(), session => Assert.False(policy.CanEnroll(session, Enrollment, Now)));
        var replacedSession = Session with { SessionId = Guid.NewGuid() };
        Assert.False(policy.CanConsiderRelease(replacedSession, Enrollment, Challenge, Recipient, Now));
        var refreshedMfa = Session with { MfaVerifiedUtc = Now };
        Assert.False(policy.CanConsiderRelease(refreshedMfa, Enrollment, Challenge, Recipient, Now));
    }

    [Fact]
    public void RoleRemovalAdditionUnknownRolesAndPermissionLossAreDenied()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        Assert.All(ChangedRoles(), session => Assert.False(policy.CanEnroll(session, Enrollment, Now)));
    }

    [Fact]
    public void CrossAccountDeviceClinicalUnknownPartitionAndInvalidRecordAreDenied()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        Assert.All(InvalidBindings(), binding => Assert.False(policy.CanEnroll(Session, Enrollment with { Binding = binding }, Now)));
        Assert.False(policy.CanEnroll(Session, Enrollment with { IsActive = false }, Now));
    }

    [Fact]
    public void ExpiredConsumedFutureAndOverlongChallengesAreDenied()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        Assert.All(InvalidChallenges(), challenge => Assert.False(policy.CanConsiderRelease(Session, Enrollment, challenge, Recipient, Now)));
    }

    [Fact]
    public void RecipientMismatchNoncanonicalAndMalformedThumbprintsAreDenied()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        string?[] invalid = [null, new('B', 64), new('a', 64), new('Z', 64), "AA", string.Empty];
        Assert.All(invalid, thumbprint => Assert.False(policy.CanConsiderRelease(Session, Enrollment, Challenge, thumbprint, Now)));
    }

    [Fact]
    public void EnrolledRecordVersionAndIdentityMustMatchChallenge()
    {
        using var provider = CreateProvider();
        var policy = provider.GetRequiredService<IOfflineRecoveryEligibilityPolicy>();
        var updated = Enrollment with { Binding = Binding with { Version = 2 } };
        Assert.False(policy.CanConsiderRelease(Session, updated, Challenge, Recipient, Now));
        var changed = Challenge with { Binding = Binding with { RecordId = Guid.NewGuid() } };
        Assert.False(policy.CanConsiderRelease(Session, Enrollment, changed, Recipient, Now));
    }

    private static SessionValidationResult[] InvalidSessions() =>
    [
        Session with { IsValid = false, FailureReason = "device_blocked" },
        Session with { IsValid = false, FailureReason = "session_revoked" },
        Session with { AccountId = Guid.NewGuid() }, Session with { DeviceId = "desk-02" },
        Session with { SessionId = null }, Session with { SessionId = Guid.Empty },
        Session with { MfaVerifiedUtc = null }, Session with { FailureReason = "inconsistent" }
    ];

    private static SessionValidationResult[] ChangedRoles() =>
    [
        Session with { Roles = [] },
        Session with { Roles = [ClinicRole.Owner] },
        Session with { Roles = [ClinicRole.Receptionist, ClinicRole.Administrator] },
        Session with { Roles = [(ClinicRole)999] },
        Session with { Permissions = [] }
    ];

    private static OfflineRecoveryBinding[] InvalidBindings() =>
    [
        Binding with { AccountId = Guid.NewGuid() }, Binding with { DeviceId = "desk-02" },
        Binding with { Partition = "clinical" }, Binding with { Partition = "unknown" },
        Binding with { RecordId = Guid.Empty }, Binding with { Version = 0 },
        Binding with { DeviceId = string.Empty }
    ];

    private static OfflineRecoveryChallenge[] InvalidChallenges() =>
    [
        Challenge with { IsConsumed = true }, Challenge with { ExpiresUtc = Now },
        Challenge with { IssuedUtc = Now.AddSeconds(1) },
        Challenge with { ExpiresUtc = Now.AddMinutes(2) },
        Challenge with { IssuedUtc = Session.MfaVerifiedUtc!.Value.AddSeconds(-1) },
        Challenge with { ChallengeId = Guid.Empty }, Challenge with { SessionId = Guid.NewGuid() }
    ];

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddAccessModule();
        return services.BuildServiceProvider();
    }
}
