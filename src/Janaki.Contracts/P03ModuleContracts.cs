namespace Janaki.Contracts;

public sealed record PatientSummaryDto(Guid PatientId, string ClinicNumber, string FullName, bool IsActive)
{
    public override string ToString() => $"PatientSummaryDto {{ PatientId = {PatientId}, IsActive = {IsActive} }}";
}

public interface IPatientSummaryPort
{
    Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
}

public sealed record TreatmentSummaryDto(Guid TreatmentId, string Code, string Name,
    int DefaultDurationMinutes, decimal DefaultFeeNpr, bool IsActive);

public interface ITreatmentCataloguePort
{
    Task<TreatmentSummaryDto?> FindAsync(Guid actorAccountId, Guid treatmentId, CancellationToken cancellationToken);
    Task<TreatmentSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid treatmentId, CancellationToken cancellationToken);
}
