using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Modules.Appointments;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class PublicRequestInboxTests
{
    private static readonly DateTimeOffset FixedNow = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task PullAndAcknowledgeQueuesPendingReviewAndAudits()
    {
        var h = new PublicRequestInboxHarness();
        var input = SampleInput(Guid.NewGuid(), "hash-1", new DateOnly(2027, 1, 5), FixedNow.AddHours(-2));
        var result = await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, input, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Request);
        Assert.Equal(PulledRequestStatus.PendingReview, result.Request!.Status);
        Assert.Equal(FixedNow, result.Request.PulledUtc);
        Assert.Contains(h.Audit.Entries, e => e.Action == "appointments.public_request.pulled" && e.Outcome == "accepted");
    }

    [Fact]
    public async Task PullAndAcknowledgeReplaysIdempotentlyWhenHashMatches()
    {
        var h = new PublicRequestInboxHarness();
        var input = SampleInput(Guid.NewGuid(), "hash-same", new DateOnly(2027, 1, 6), FixedNow.AddHours(-1));
        var first = await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, input, CancellationToken.None);
        h.Clock.UtcNow = FixedNow.AddMinutes(15);
        var replay = await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, input, CancellationToken.None);
        Assert.Equal("idempotent_replay", replay.Outcome);
        Assert.Equal(first.Request, replay.Request);
    }

    [Fact]
    public async Task PullAndAcknowledgeRejectsAndAuditsTamperedPayloadHash()
    {
        var h = new PublicRequestInboxHarness();
        var id = Guid.NewGuid();
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(id, "hash-orig", new DateOnly(2027, 1, 6), FixedNow), CancellationToken.None);
        var tampered = await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(id, "hash-tampered", new DateOnly(2027, 1, 6), FixedNow), CancellationToken.None);
        Assert.Equal("payload_hash_mismatch", tampered.Outcome);
        Assert.Null(tampered.Request);
        Assert.Contains(h.Audit.Entries, e => e.Action == "appointments.public_request.tampered" && e.Outcome == "payload_hash_mismatch");
    }

    [Theory]
    [InlineData(true, "hash", "Label", "CLEAN", "Morning")]
    [InlineData(false, " ", "Label", "CLEAN", "Morning")]
    [InlineData(false, "hash", "", "CLEAN", "Morning")]
    [InlineData(false, "hash", "Label", " ", "Morning")]
    [InlineData(false, "hash", "Label", "CLEAN", "")]
    public async Task PullAndAcknowledgeRejectsInvalidInput(bool emptyId, string hash, string label, string code, string window)
    {
        var h = new PublicRequestInboxHarness();
        var input = new PulledPublicRequestInput(emptyId ? Guid.Empty : Guid.NewGuid(), hash, label, code, new DateOnly(2027, 1, 7), window, FixedNow);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, input, CancellationToken.None));
    }

    [Fact]
    public async Task ListPendingOrdersByPreferredDateThenSubmittedUtc()
    {
        var h = new PublicRequestInboxHarness();
        var idLateDay = Guid.NewGuid();
        var idEarlyLaterSub = Guid.NewGuid();
        var idEarlyFirstSub = Guid.NewGuid();
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(idLateDay, "h1", new DateOnly(2027, 1, 10), FixedNow.AddHours(-3)), CancellationToken.None);
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(idEarlyLaterSub, "h2", new DateOnly(2027, 1, 8), FixedNow.AddHours(-1)), CancellationToken.None);
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(idEarlyFirstSub, "h3", new DateOnly(2027, 1, 8), FixedNow.AddHours(-2)), CancellationToken.None);
        var pending = await h.Sut.ListPendingAsync(h.DentistId, CancellationToken.None);
        Assert.Equal([idEarlyFirstSub, idEarlyLaterSub, idLateDay], pending.Select(p => p.ExternalRequestId).ToArray());
    }

    [Theory]
    [InlineData(true, PulledRequestStatus.ReviewedAsDraft)]
    [InlineData(false, PulledRequestStatus.Dismissed)]
    public async Task MarkReviewedTransitionsPendingRequestAndRemovesFromPendingList(bool convertedToDraft, string expectedStatus)
    {
        var h = new PublicRequestInboxHarness();
        var id = Guid.NewGuid();
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(id, "h1", new DateOnly(2027, 1, 9), FixedNow), CancellationToken.None);
        h.Clock.UtcNow = FixedNow.AddMinutes(30);
        var reviewed = await h.Sut.MarkReviewedAsync(h.ReceptionistId, id, convertedToDraft, "  checked by desk  ", CancellationToken.None);
        Assert.Equal("accepted", reviewed.Outcome);
        Assert.Equal(expectedStatus, reviewed.Request!.Status);
        Assert.Equal(h.ReceptionistId, reviewed.Request.ReviewedByAccountId);
        Assert.Equal("checked by desk", reviewed.Request.ReviewNote);
        Assert.Empty(await h.Sut.ListPendingAsync(h.ReceptionistId, CancellationToken.None));
    }

    [Fact]
    public async Task MarkReviewedReturnsNotFoundAndInvalidStateWhenAlreadyReviewed()
    {
        var h = new PublicRequestInboxHarness();
        var missing = await h.Sut.MarkReviewedAsync(h.ReceptionistId, Guid.NewGuid(), true, null, CancellationToken.None);
        Assert.Equal("not_found", missing.Outcome);
        var id = Guid.NewGuid();
        await h.Sut.PullAndAcknowledgeAsync(h.ReceptionistId, SampleInput(id, "h1", new DateOnly(2027, 1, 9), FixedNow), CancellationToken.None);
        await h.Sut.MarkReviewedAsync(h.ReceptionistId, id, true, "drafted", CancellationToken.None);
        var second = await h.Sut.MarkReviewedAsync(h.ReceptionistId, id, false, "late dismiss", CancellationToken.None);
        Assert.Equal("invalid_state", second.Outcome);
        Assert.Equal(PulledRequestStatus.ReviewedAsDraft, second.Request!.Status);
    }

    [Fact]
    public async Task RbacDeniesUnauthorizedOrInactiveActorsAndAuditsDenial()
    {
        var h = new PublicRequestInboxHarness();
        var input = SampleInput(Guid.NewGuid(), "h1", new DateOnly(2027, 1, 9), FixedNow);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.PullAndAcknowledgeAsync(h.DentistId, input, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.MarkReviewedAsync(h.DentistId, input.ExternalRequestId, true, null, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.ListPendingAsync(h.InactiveId, CancellationToken.None));
        Assert.Equal(3, h.Audit.Entries.Count(e => e.Outcome == "denied"));
    }

    private static PulledPublicRequestInput SampleInput(Guid id, string hash, DateOnly date, DateTimeOffset submittedUtc) =>
        new(id, hash, "Synthetic Requester", "CLEANING", date, "Morning", submittedUtc);

    private sealed class PublicRequestInboxHarness
    {
        public FakeStaffAccountStore Staff { get; } = new();
        public FakeAuditPort Audit { get; } = new();
        public FakeClinicalClock Clock { get; } = new(FixedNow);
        public IPublicRequestInboxPort Sut { get; }
        public Guid ReceptionistId { get; }
        public Guid DentistId { get; }
        public Guid InactiveId { get; }

        public PublicRequestInboxHarness()
        {
            ReceptionistId = AddStaff("receptionist", true, ClinicRole.Receptionist);
            DentistId = AddStaff("dentist", true, ClinicRole.Dentist);
            InactiveId = AddStaff("inactive", false, ClinicRole.Receptionist);
            Sut = BuildProvider().GetRequiredService<IPublicRequestInboxPort>();
        }

        private ServiceProvider BuildProvider()
        {
            var services = new ServiceCollection();
            services.AddJanakiInfrastructure(allowInMemoryFallback: true);
            services.AddAppointmentsModule();
            services.AddSingleton<IStaffAccountStore>(Staff);
            services.AddSingleton<IAuthorizationPort>(new AppointmentsAuthPort());
            services.AddSingleton<IActivityAuditPort>(Audit);
            services.AddSingleton<IClinicClock>(Clock);
            return services.BuildServiceProvider();
        }

        private Guid AddStaff(string username, bool isActive, params ClinicRole[] roles)
        {
            var id = Guid.NewGuid();
            Staff.Add(new(id, username, username, "hash", "stamp", "secret", 0, isActive, 0, null, roles));
            return id;
        }
    }

    private sealed class AppointmentsAuthPort : IAuthorizationPort
    {
        public IReadOnlyCollection<string> ResolvePermissions(IReadOnlyCollection<ClinicRole> roles)
        {
            var perms = new HashSet<string>(StringComparer.Ordinal);
            if (roles.Contains(ClinicRole.Receptionist)) perms.UnionWith([ClinicPermissions.AppointmentsRead, ClinicPermissions.AppointmentsWrite]);
            if (roles.Contains(ClinicRole.Dentist)) perms.Add(ClinicPermissions.AppointmentsRead);
            return perms;
        }

        public bool HasPermission(IReadOnlyCollection<ClinicRole> roles, string permission) =>
            ResolvePermissions(roles).Contains(permission, StringComparer.Ordinal);
    }
}
