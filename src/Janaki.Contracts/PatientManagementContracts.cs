namespace Janaki.Contracts;

public sealed record PatientDemographicsInput(string FullName, string? Phone, DateOnly? DateOfBirth, string? NotesNonClinical)
{
    public override string ToString() => "PatientDemographicsInput { [REDACTED] }";
}

public sealed record CreatePatientRequest(Guid PatientId, string ClinicNumber, PatientDemographicsInput Demographics, bool ConfirmDuplicate = false)
{
    public override string ToString() => $"CreatePatientRequest {{ PatientId = {PatientId}, Demographics = [REDACTED] }}";
}

public sealed record UpdatePatientRequest(long ExpectedRowVersion, PatientDemographicsInput Demographics, bool ConfirmDuplicate = false)
{
    public override string ToString() => $"UpdatePatientRequest {{ ExpectedRowVersion = {ExpectedRowVersion}, Demographics = [REDACTED] }}";
}

public sealed record PatientDetailsDto(Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    DateOnly? DateOfBirth, string NotesNonClinical, bool IsActive, long RowVersion, DateTimeOffset CreatedUtc, DateTimeOffset UpdatedUtc)
{
    public override string ToString() => $"PatientDetailsDto {{ PatientId = {PatientId}, Demographics = [REDACTED] }}";
}

public sealed record PatientRecord(Guid PatientId, string ClinicNumber, string FullName, string? Phone,
    DateOnly? DateOfBirth, string NotesNonClinical, bool IsActive, long RowVersion, DateTimeOffset CreatedUtc, DateTimeOffset UpdatedUtc)
{
    public override string ToString() => $"PatientRecord {{ PatientId = {PatientId}, Demographics = [REDACTED] }}";
}

public sealed record PatientSearchCriteria(string? NormalizedName, string? NormalizedPhone)
{
    /// <summary>No search text: list the first records the actor may read, up to the service limit.</summary>
    public static PatientSearchCriteria ListAll { get; } = new(null, null);

    public bool IsListAll => NormalizedName is null && NormalizedPhone is null;

    public override string ToString() => "PatientSearchCriteria { [REDACTED] }";
}

public sealed record PatientMutationResult(string Outcome, PatientDetailsDto? Patient, IReadOnlyList<Guid> DuplicatePatientIds)
{
    public override string ToString() => $"PatientMutationResult {{ Outcome = {Outcome}, PatientId = {Patient?.PatientId} }}";
}

public interface IPatientRepository
{
    Task<PatientRecord?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PatientRecord>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<PatientRecord?> FindForBookingAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PatientRecord>> SearchAsync(PatientSearchCriteria criteria, IReadOnlyCollection<Guid>? assignedIds, int limit, CancellationToken cancellationToken);
    Task<bool> TryInsertAsync(PatientRecord patient, CancellationToken cancellationToken);
    Task<bool> TryUpdateAsync(PatientRecord patient, long expectedRowVersion, CancellationToken cancellationToken);
}

// A dentist is responsible for every patient they have treated or will treat; cancelled and missed visits do not count.
public interface IPatientAssignmentPort
{
    Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, CancellationToken cancellationToken);
}

public interface IPatientAssignmentRepository
{
    Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, CancellationToken cancellationToken);
}

public interface IPatientManagementPort
{
    Task<PatientDetailsDto?> GetAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PatientDetailsDto>> SearchAsync(Guid actorAccountId, string search, CancellationToken cancellationToken);
    Task<PatientMutationResult> CreateAsync(Guid actorAccountId, CreatePatientRequest request, CancellationToken cancellationToken);
    Task<PatientMutationResult> UpdateAsync(Guid actorAccountId, Guid patientId, UpdatePatientRequest request, CancellationToken cancellationToken);
    Task<PatientMutationResult> DeactivateAsync(Guid actorAccountId, Guid patientId, long expectedRowVersion, CancellationToken cancellationToken);
}
