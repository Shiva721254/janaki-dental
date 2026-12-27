using Janaki.Contracts;

namespace Janaki.Modules.Patients.Domain;

internal sealed record PatientAggregate(PatientRecord Record)
{
    internal static PatientAggregate Create(CreatePatientRequest request, DateTimeOffset now, DateOnly clinicToday)
    {
        if (request.PatientId == Guid.Empty) throw new ArgumentException("invalid_patient_id");
        var demographics = PatientRules.Normalize(request.Demographics, clinicToday);
        var number = PatientRules.NormalizeClinicNumber(request.ClinicNumber);
        return new(new PatientRecord(request.PatientId, number, demographics.FullName, demographics.Phone,
            demographics.DateOfBirth, demographics.NotesNonClinical ?? "", true, 1, now, now));
    }

    internal PatientAggregate? Update(UpdatePatientRequest request, DateTimeOffset now, DateOnly clinicToday)
    {
        if (!CanChange(request.ExpectedRowVersion, now)) return null;
        var input = PatientRules.Normalize(request.Demographics, clinicToday);
        return new(ApplyDetails(input, now));
    }

    private PatientRecord ApplyDetails(PatientDemographicsInput input, DateTimeOffset now) => Record with
    {
        FullName = input.FullName,
        Phone = input.Phone,
        DateOfBirth = input.DateOfBirth,
        NotesNonClinical = input.NotesNonClinical ?? "",
        RowVersion = Record.RowVersion + 1,
        UpdatedUtc = now
    };

    internal PatientAggregate? Deactivate(long expectedRowVersion, DateTimeOffset now) =>
        CanChange(expectedRowVersion, now) ? new(Record with { IsActive = false, RowVersion = Record.RowVersion + 1, UpdatedUtc = now }) : null;

    private bool CanChange(long expectedRowVersion, DateTimeOffset now) =>
        Record.IsActive && Record.RowVersion is > 0 and < long.MaxValue && Record.RowVersion == expectedRowVersion && now >= Record.UpdatedUtc;

    internal PatientDetailsDto ToDto() => new(Record.PatientId, Record.ClinicNumber, Record.FullName, Record.Phone,
        Record.DateOfBirth, Record.NotesNonClinical, Record.IsActive, Record.RowVersion, Record.CreatedUtc, Record.UpdatedUtc);
}
