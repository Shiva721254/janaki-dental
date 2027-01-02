using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Modules.Appointments;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class RecallReminderTests
{
    private static readonly DateTimeOffset FixedUtc = new(2027, 1, 1, 19, 0, 0, TimeSpan.Zero); // 2027-01-02 00:45 NPT (+05:45)

    [Fact]
    public async Task CreateRecallSucceedsAndAudits()
    {
        var h = new RecallHarness();
        var request = new CreateRecallReminderRequest(Guid.NewGuid(), h.PatientId, new DateOnly(2027, 1, 10), " 6-month scaling ", "  prefer morning  ");
        var result = await h.Sut.CreateAsync(h.ReceptionistId, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Recall);
        Assert.Equal(RecallStatus.Pending, result.Recall!.Status);
        Assert.Equal("6-month scaling", result.Recall.Reason);
        Assert.Equal("prefer morning", result.Recall.Notes);
        Assert.False(result.Recall.IsOverdue);
        Assert.Contains(h.Audit.Entries, e => e.Action == "appointments.recall.create" && e.Outcome == "accepted");
    }

    [Fact]
    public async Task OverdueDetectionUsesKathmanduNptCalendarDate()
    {
        var h = new RecallHarness();
        var dueJan1 = new CreateRecallReminderRequest(Guid.NewGuid(), h.PatientId, new DateOnly(2027, 1, 1), "Overdue in NPT");
        var dueJan2 = new CreateRecallReminderRequest(Guid.NewGuid(), h.PatientId, new DateOnly(2027, 1, 2), "Due today in NPT");
        var first = await h.Sut.CreateAsync(h.ReceptionistId, dueJan1, CancellationToken.None);
        var second = await h.Sut.CreateAsync(h.ReceptionistId, dueJan2, CancellationToken.None);
        Assert.True(first.Recall!.IsOverdue);
        Assert.False(second.Recall!.IsOverdue);
    }

    [Fact]
    public async Task ListDueFiltersByCutoffAndOrdersByDueDateThenCreatedUtc()
    {
        var h = new RecallHarness();
        var idLate = Guid.NewGuid();
        var idEarlySecond = Guid.NewGuid();
        var idEarlyFirst = Guid.NewGuid();
        await h.Sut.CreateAsync(h.ReceptionistId, new(idLate, h.PatientId, new DateOnly(2027, 1, 20), "Outside cutoff"), CancellationToken.None);
        await h.Sut.CreateAsync(h.ReceptionistId, new(idEarlyFirst, h.PatientId, new DateOnly(2027, 1, 5), "First"), CancellationToken.None);
        h.Clock.UtcNow = FixedUtc.AddMinutes(10);
        await h.Sut.CreateAsync(h.ReceptionistId, new(idEarlySecond, h.PatientId, new DateOnly(2027, 1, 5), "Second"), CancellationToken.None);
        var due = await h.Sut.ListDueAsync(h.DentistId, new DateOnly(2027, 1, 10), CancellationToken.None);
        Assert.Equal([idEarlyFirst, idEarlySecond], due.Select(r => r.RecallId).ToArray());
    }

    [Fact]
    public async Task ListByPatientReturnsOnlyMatchingPatientOrdered()
    {
        var h = new RecallHarness();
        var otherPatientId = h.AddPatient("JDC-002", "Synthetic Patient Two");
        var idLater = Guid.NewGuid();
        var idEarlier = Guid.NewGuid();
        await h.Sut.CreateAsync(h.ReceptionistId, new(idLater, h.PatientId, new DateOnly(2027, 2, 1), "Later"), CancellationToken.None);
        await h.Sut.CreateAsync(h.ReceptionistId, new(Guid.NewGuid(), otherPatientId, new DateOnly(2027, 1, 3), "Other patient"), CancellationToken.None);
        await h.Sut.CreateAsync(h.ReceptionistId, new(idEarlier, h.PatientId, new DateOnly(2027, 1, 4), "Earlier"), CancellationToken.None);
        var list = await h.Sut.ListByPatientAsync(h.DentistId, h.PatientId, CancellationToken.None);
        Assert.Equal([idEarlier, idLater], list.Select(r => r.RecallId).ToArray());
    }

    [Fact]
    public async Task UpdateStatusTransitionsRecallClearsOverdueAndRemovesFromDueList()
    {
        var h = new RecallHarness();
        var recallId = Guid.NewGuid();
        await h.Sut.CreateAsync(h.ReceptionistId, new(recallId, h.PatientId, new DateOnly(2027, 1, 1), "Checkup"), CancellationToken.None);
        h.Clock.UtcNow = FixedUtc.AddMinutes(30);
        var updated = await h.Sut.UpdateStatusAsync(h.ReceptionistId, recallId, new(RecallStatus.Contacted, "  Called patient  "), CancellationToken.None);
        Assert.Equal("accepted", updated.Outcome);
        Assert.Equal(RecallStatus.Contacted, updated.Recall!.Status);
        Assert.False(updated.Recall.IsOverdue);
        Assert.Equal(("Called patient", h.ReceptionistId), (updated.Recall.Notes, updated.Recall.UpdatedByAccountId));
        Assert.Empty(await h.Sut.ListDueAsync(h.ReceptionistId, new DateOnly(2027, 1, 31), CancellationToken.None));
    }

    [Fact]
    public async Task UpdateStatusRejectsInvalidStatusAndReturnsNotFoundForMissingRecall()
    {
        var h = new RecallHarness();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            h.Sut.UpdateStatusAsync(h.ReceptionistId, Guid.NewGuid(), new("unknown_status"), CancellationToken.None));
        var missing = await h.Sut.UpdateStatusAsync(h.ReceptionistId, Guid.NewGuid(), new(RecallStatus.Scheduled), CancellationToken.None);
        Assert.Equal("not_found", missing.Outcome);
    }

    [Fact]
    public async Task CreateRejectsMissingPatientAndDuplicateRecall()
    {
        var h = new RecallHarness();
        var missing = await h.Sut.CreateAsync(h.ReceptionistId, new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2027, 1, 10), "Scaling"), CancellationToken.None);
        Assert.Equal("patient_not_found", missing.Outcome);
        var recallId = Guid.NewGuid();
        var first = await h.Sut.CreateAsync(h.ReceptionistId, new(recallId, h.PatientId, new DateOnly(2027, 1, 10), "Scaling"), CancellationToken.None);
        var duplicate = await h.Sut.CreateAsync(h.ReceptionistId, new(recallId, h.PatientId, new DateOnly(2027, 1, 11), "Duplicate"), CancellationToken.None);
        Assert.Equal("accepted", first.Outcome);
        Assert.Equal("duplicate_recall", duplicate.Outcome);
    }

    [Theory]
    [InlineData(true, false, "Scaling")]
    [InlineData(false, true, "Scaling")]
    [InlineData(false, false, "   ")]
    public async Task CreateRejectsInvalidRequestFields(bool emptyRecallId, bool emptyPatientId, string reason)
    {
        var h = new RecallHarness();
        var request = new CreateRecallReminderRequest(
            emptyRecallId ? Guid.Empty : Guid.NewGuid(),
            emptyPatientId ? Guid.Empty : h.PatientId,
            new DateOnly(2027, 1, 10),
            reason);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Sut.CreateAsync(h.ReceptionistId, request, CancellationToken.None));
    }

    [Fact]
    public async Task RbacDeniesUnauthorizedOrInactiveActorsAndAuditsDenial()
    {
        var h = new RecallHarness();
        var req = new CreateRecallReminderRequest(Guid.NewGuid(), h.PatientId, new DateOnly(2027, 1, 10), "Scaling");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.CreateAsync(h.DentistId, req, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.UpdateStatusAsync(h.DentistId, req.RecallId, new(RecallStatus.Dismissed), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.ListDueAsync(h.InactiveId, new DateOnly(2027, 1, 10), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Sut.ListByPatientAsync(h.InactiveId, h.PatientId, CancellationToken.None));
        Assert.Equal(4, h.Audit.Entries.Count(e => e.Outcome == "denied"));
    }

    [Fact]
    public async Task DentistSeesRecallsOfAssignedPatientsOnly()
    {
        var h = new RecallHarness();
        var unassigned = h.AddPatient("JDC-003", "Synthetic Patient Three");
        var due = new DateOnly(2027, 1, 5);
        await h.Sut.CreateAsync(h.ReceptionistId, new(Guid.NewGuid(), h.PatientId, due, "Own"), CancellationToken.None);
        await h.Sut.CreateAsync(h.ReceptionistId, new(Guid.NewGuid(), unassigned, due, "Other"), CancellationToken.None);
        Assert.Equal(h.PatientId, Assert.Single(await h.Sut.ListDueAsync(h.DentistId, due, CancellationToken.None)).PatientId);
        Assert.Empty(await h.Sut.ListByPatientAsync(h.DentistId, unassigned, CancellationToken.None));
        Assert.Equal(2, (await h.Sut.ListDueAsync(h.ReceptionistId, due, CancellationToken.None)).Count);
    }

    private sealed class RecallHarness
    {
        public FakeStaffAccountStore Staff { get; } = new();
        public FakeAuditPort Audit { get; } = new();
        public FakeClinicalClock Clock { get; } = new(FixedUtc);
        public FakePatientSummaryPort Patients { get; } = new();
        public FakeAssignments Assignments { get; } = new();
        public IRecallReminderPort Sut { get; }
        public Guid ReceptionistId { get; }
        public Guid DentistId { get; }
        public Guid InactiveId { get; }
        public Guid PatientId { get; }

        public RecallHarness()
        {
            ReceptionistId = AddStaff("receptionist", true, ClinicRole.Receptionist);
            DentistId = AddStaff("dentist", true, ClinicRole.Dentist);
            InactiveId = AddStaff("inactive", false, ClinicRole.Receptionist);
            PatientId = AddPatient("JDC-001", "Synthetic Patient One");
            Assignments.PatientIds.Add(PatientId);
            Sut = BuildProvider().GetRequiredService<IRecallReminderPort>();
        }

        public Guid AddPatient(string number, string fullName)
        {
            var id = Guid.NewGuid();
            Patients.Add(new(id, number, fullName, true));
            return id;
        }

        private ServiceProvider BuildProvider()
        {
            var services = new ServiceCollection();
            services.AddJanakiInfrastructure(allowInMemoryFallback: true);
            services.AddAppointmentsModule();
            services.AddSingleton<IPatientSummaryPort>(Patients);
            services.AddSingleton<IPatientAssignmentPort>(Assignments);
            services.AddSingleton<IStaffAccountStore>(Staff);
            services.AddSingleton<IAuthorizationPort>(new RecallAuthPort());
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

    private sealed class FakeAssignments : IPatientAssignmentPort
    {
        public HashSet<Guid> PatientIds { get; } = [];

        public Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Guid>>(PatientIds);
    }

    private sealed class FakePatientSummaryPort : IPatientSummaryPort
    {
        private readonly Dictionary<Guid, PatientSummaryDto> _patients = [];

        public void Add(PatientSummaryDto patient) => _patients[patient.PatientId] = patient;

        public Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken) =>
            Task.FromResult(_patients.GetValueOrDefault(patientId));

        public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken) =>
            Task.FromResult(_patients.GetValueOrDefault(patientId));
    }

    private sealed class RecallAuthPort : IAuthorizationPort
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
