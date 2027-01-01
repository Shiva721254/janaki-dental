using Janaki.Contracts;
using Janaki.Modules.Clinical;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Unit.Tests;

internal sealed class ClinicalTestHarness
{
    public static readonly DateTimeOffset FixedNow = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    public static readonly string ValidSha = new('a', 64);

    public FakeClinicalRepository Repo { get; } = new();
    public FakeClinicalImageStorage Storage { get; } = new();
    public FakePatientSummaryPort Patients { get; } = new();
    public FakeStaffAccountStore Staff { get; } = new();
    public FakeAuditPort Audit { get; } = new();
    public FakeClinicalClock Clock { get; } = new(FixedNow);
    public IClinicalManagementPort Sut { get; }
    public IModuleDescriptor Descriptor { get; }

    public Guid DentistId { get; }
    public Guid UnassignedDentistId { get; }
    public Guid AssistantId { get; }
    public Guid ReceptionistId { get; }
    public Guid InactiveDentistId { get; }
    public Guid PatientId { get; } = Guid.NewGuid();
    public Guid OtherPatientId { get; } = Guid.NewGuid();

    public ClinicalTestHarness()
    {
        DentistId = AddStaff("dentist", true, ClinicRole.Dentist);
        UnassignedDentistId = AddStaff("unassigned", true, ClinicRole.Dentist);
        AssistantId = AddStaff("assistant", true, ClinicRole.DentalAssistant);
        ReceptionistId = AddStaff("receptionist", true, ClinicRole.Receptionist);
        InactiveDentistId = AddStaff("inactive", false, ClinicRole.Dentist);
        SeedPatients();
        var provider = BuildProvider();
        Sut = provider.GetRequiredService<IClinicalManagementPort>();
        Descriptor = provider.GetRequiredService<IModuleDescriptor>();
    }

    private void SeedPatients()
    {
        Patients.Add(PatientId, "JDC-001", "Synthetic Patient A");
        Patients.Add(OtherPatientId, "JDC-002", "Synthetic Patient B");
        Patients.Refused.Add((UnassignedDentistId, PatientId));
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddClinicalModule();
        services.AddSingleton<IClinicalRepository>(Repo);
        services.AddSingleton<IClinicalImageStoragePort>(Storage);
        services.AddSingleton<IPatientSummaryPort>(Patients);
        services.AddSingleton<IStaffAccountStore>(Staff);
        services.AddSingleton<IAuthorizationPort>(new FakeAuthorizationPort());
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

internal sealed class FakeClinicalClock(DateTimeOffset initial) : IClinicClock
{
    public DateTimeOffset UtcNow { get; set; } = initial;
    public string ClinicTimeZoneId => "Asia/Kathmandu";
    public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
}

internal sealed class FakeAuthorizationPort : IAuthorizationPort
{
    public IReadOnlyCollection<string> ResolvePermissions(IReadOnlyCollection<ClinicRole> roles)
    {
        var perms = new HashSet<string>(StringComparer.Ordinal);
        if (roles.Contains(ClinicRole.Dentist)) perms.UnionWith([ClinicPermissions.ClinicalRead, ClinicPermissions.ClinicalWrite]);
        if (roles.Contains(ClinicRole.DentalAssistant)) perms.Add(ClinicPermissions.ClinicalRead);
        return perms;
    }

    public bool HasPermission(IReadOnlyCollection<ClinicRole> roles, string permission) =>
        ResolvePermissions(roles).Contains(permission, StringComparer.Ordinal);
}

internal sealed class FakeAuditPort : IActivityAuditPort
{
    public List<ActivityAuditEntry> Entries { get; } = [];

    public Task RecordAsync(Guid? actor, string action, string resourceType, string resourceId, string outcome, CancellationToken ct)
    {
        Entries.Add(new(Guid.NewGuid(), DateTimeOffset.UtcNow, actor, null, action, resourceType, resourceId, outcome));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ActivityAuditEntry>>(Entries.TakeLast(limit).ToArray());
}

internal sealed class FakePatientSummaryPort : IPatientSummaryPort
{
    private readonly Dictionary<Guid, PatientSummaryDto> _items = [];

    // Mirrors the Patients module, which refuses a dentist who is not assigned to the patient.
    public HashSet<(Guid Actor, Guid Patient)> Refused { get; } = [];

    public void Add(Guid id, string number, string name) => _items[id] = new(id, number, name, true);

    public Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken ct) =>
        Refused.Contains((actorAccountId, patientId))
            ? throw new UnauthorizedAccessException("patient_access_denied")
            : Task.FromResult(_items.GetValueOrDefault(patientId));

    public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken ct) =>
        FindAsync(actorAccountId, patientId, ct);
}

internal sealed class FakeClinicalImageStorage : IClinicalImageStoragePort
{
    public bool NextIntegrityResult { get; set; } = true;

    public Task<bool> VerifySyntheticObjectIntegrityAsync(string storageKey, string expectedSha256Hex, CancellationToken ct) =>
        Task.FromResult(NextIntegrityResult);
}

internal sealed class FakeStaffAccountStore : IStaffAccountStore
{
    private readonly Dictionary<Guid, StaffAccountRecord> _accounts = [];

    public void Add(StaffAccountRecord account) => _accounts[account.AccountId] = account;

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken ct) =>
        Task.FromResult(_accounts.GetValueOrDefault(accountId));

    public Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken ct) =>
        Task.FromResult(_accounts.Values.FirstOrDefault(a => a.Username == username));

    public Task<bool> TryBootstrapInitialOwnerAndDeviceAsync(StaffAccountRecord owner, IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes, RegisteredDeviceRecord initialDevice, ActivityAuditEntry bootstrapAuditEntry, DateTimeOffset completedUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task CreateAsync(StaffAccountRecord account, IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes, CancellationToken ct) => throw new NotImplementedException();
    public Task<FailedAttemptOutcome> RecordFailedAttemptAsync(Guid accountId, int maxAttempts, DateTimeOffset lockoutUntilUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task ResetFailedAttemptsAsync(Guid accountId, CancellationToken ct) => throw new NotImplementedException();
    public Task<bool> TryConsumeTotpStepAsync(Guid accountId, string expectedSecurityStamp, long matchedStep, DateTimeOffset nowUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task DeactivateAsync(Guid accountId, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task UpdatePasswordAsync(Guid accountId, string newPasswordHash, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task ResetMfaAtomicAsync(Guid accountId, string newProtectedSecret, string newSecurityStamp, IReadOnlyCollection<RecoveryCodeRecord> newRecoveryCodes, DateTimeOffset revokedUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken ct) => throw new NotImplementedException();
    public Task<bool> TryConsumeRecoveryCodeAsync(Guid accountId, string codeHash, DateTimeOffset usedUtc, CancellationToken ct) => throw new NotImplementedException();
}

internal sealed class FakeClinicalRepository : IClinicalRepository
{
    public Dictionary<Guid, MedicalHistoryEntryRecord> History { get; } = [];
    public Dictionary<Guid, DentalChartEntryRecord> Chart { get; } = [];
    public Dictionary<Guid, ClinicalVisitRecord> Visits { get; } = [];
    public Dictionary<Guid, TreatmentPlanRecord> Plans { get; } = [];
    public Dictionary<Guid, ClinicalImageMetadataRecord> Images { get; } = [];
    public bool ForcePlanUpdateConflict { get; set; }

    public Task<IReadOnlyList<MedicalHistoryEntryRecord>> ListMedicalHistoryAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MedicalHistoryEntryRecord>>(History.Values.Where(h => h.PatientId == patientId).ToArray());

    public Task<MedicalHistoryEntryRecord?> FindMedicalHistoryAsync(Guid entryId, CancellationToken ct) =>
        Task.FromResult(History.GetValueOrDefault(entryId));

    public Task<bool> TryInsertMedicalHistoryAsync(MedicalHistoryEntryRecord entry, CancellationToken ct) =>
        Task.FromResult(History.TryAdd(entry.EntryId, entry));

    public Task<IReadOnlyList<DentalChartEntryRecord>> ListDentalChartAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DentalChartEntryRecord>>(Chart.Values.Where(c => c.PatientId == patientId).ToArray());

    public Task<DentalChartEntryRecord?> FindDentalChartEntryAsync(Guid entryId, CancellationToken ct) =>
        Task.FromResult(Chart.GetValueOrDefault(entryId));

    public Task<bool> TryInsertDentalChartEntryAsync(DentalChartEntryRecord entry, CancellationToken ct) =>
        Task.FromResult(Chart.TryAdd(entry.EntryId, entry));

    public Task<IReadOnlyList<ClinicalVisitRecord>> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ClinicalVisitRecord>>(Visits.Values.Where(v => v.PatientId == patientId).ToArray());

    public Task<ClinicalVisitRecord?> FindVisitAsync(Guid visitId, CancellationToken ct) =>
        Task.FromResult(Visits.GetValueOrDefault(visitId));

    public Task<bool> TryInsertVisitAsync(ClinicalVisitRecord visit, CancellationToken ct) =>
        Task.FromResult(Visits.TryAdd(visit.VisitId, visit));

    public Task<bool> TryUpdateVisitAsync(ClinicalVisitRecord visit, long expectedRowVersion, CancellationToken ct)
    {
        if (!Visits.TryGetValue(visit.VisitId, out var current) || current.RowVersion != expectedRowVersion)
            return Task.FromResult(false);
        Visits[visit.VisitId] = visit;
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<TreatmentPlanRecord>> ListTreatmentPlansAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TreatmentPlanRecord>>(Plans.Values.Where(p => p.PatientId == patientId).ToArray());

    public Task<TreatmentPlanRecord?> FindTreatmentPlanAsync(Guid planId, CancellationToken ct) =>
        Task.FromResult(Plans.GetValueOrDefault(planId));

    public Task<bool> TryInsertTreatmentPlanAsync(TreatmentPlanRecord plan, CancellationToken ct) =>
        Task.FromResult(Plans.TryAdd(plan.PlanId, plan));

    public Task<bool> TryUpdateTreatmentPlanAsync(TreatmentPlanRecord plan, long expectedRowVersion, CancellationToken ct)
    {
        if (ForcePlanUpdateConflict || !Plans.TryGetValue(plan.PlanId, out var current) || current.RowVersion != expectedRowVersion)
            return Task.FromResult(false);
        Plans[plan.PlanId] = plan;
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<ClinicalImageMetadataRecord>> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ClinicalImageMetadataRecord>>(Images.Values.Where(i => i.PatientId == patientId).ToArray());

    public Task<ClinicalImageMetadataRecord?> FindImageAsync(Guid imageId, CancellationToken ct) =>
        Task.FromResult(Images.GetValueOrDefault(imageId));

    public Task<bool> TryInsertImageAsync(ClinicalImageMetadataRecord image, CancellationToken ct) =>
        Task.FromResult(Images.TryAdd(image.ImageId, image));

    public Task<bool> TryUpdateImageLinkAsync(Guid imageId, Guid? visitId, string reason, CancellationToken ct)
    {
        if (!Images.TryGetValue(imageId, out var current)) return Task.FromResult(false);
        Images[imageId] = current with { VisitId = visitId, LinkCorrectionReason = reason };
        return Task.FromResult(true);
    }
}
