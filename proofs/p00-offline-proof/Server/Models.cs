namespace P00ProofServer;

public sealed record StaffUser(
    string UserId,
    string Username,
    string Password,
    string Role,
    string[] AllowedParts);

public sealed record SyntheticPatient(
    Guid PatientId,
    string Name,
    string Phone);

public sealed record SyntheticAppointment(
    Guid AppointmentId,
    Guid PatientId,
    string PatientName,
    int ChairNumber,
    string DentistName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string TreatmentSummary,
    string Status,
    int Version);

public sealed record SyntheticClinicalNote(
    Guid NoteId,
    Guid PatientId,
    string AuthorUsername,
    string AllergiesStatus,
    string Diagnosis,
    string NoteText,
    DateTimeOffset CreatedUtc);

public sealed record SyntheticBill(
    Guid BillId,
    string BillNumber,
    Guid PatientId,
    decimal TotalNpr,
    decimal PaidNpr,
    decimal BalanceNpr);

public sealed record AppointmentWriteRequest(
    Guid OperationId,
    Guid PatientId,
    string PatientName,
    int ChairNumber,
    string DentistName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string TreatmentSummary,
    string OfflineAuthor,
    int ExpectedVersion);

public sealed record ClinicalNoteWriteRequest(
    Guid OperationId,
    Guid PatientId,
    string AllergiesStatus,
    string Diagnosis,
    string NoteText,
    string OfflineAuthor);

public sealed record PaymentWriteRequest(
    Guid OperationId,
    Guid BillId,
    Guid PatientId,
    decimal AmountNpr,
    string Method,
    string? QrReference,
    string OfflineAuthor);

public sealed record RecoveryKeyRegistration(
    string DeviceId,
    string Part,
    string WrappedKeyBase64);

public sealed record AuditEntry(
    Guid AuditId,
    DateTimeOffset RecordedUtc,
    string Action,
    string OfflineAuthor,
    string TransmittingUser,
    string ResourceId);

public sealed record OperationReceipt(
    Guid OperationId,
    string State,
    string ResourceId,
    string? ServerBillNumber,
    decimal? RemainingBalanceNpr,
    object? ConflictWith,
    bool IdempotentReplay);
