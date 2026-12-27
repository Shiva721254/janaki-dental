using System.Globalization;
using Janaki.Contracts;
using Janaki.Modules.Patients.Domain;

namespace Janaki.Modules.Patients;

internal sealed partial class PatientManagementService
{
    public bool Supports(OfflineMutation mutation) => mutation is SyncPatientCreate or SyncPatientUpdate or SyncPatientDeactivate;

    public async Task<PreparedSyncMutation> PrepareAsync(Guid actor, OfflineMutation mutation, CancellationToken ct)
    {
        transaction.RequireActive();
        if (mutation.ResourceId == Guid.Empty || !Supports(mutation)) throw new ArgumentException("invalid_patient_sync_operation");
        await RequireManageAsync(actor, "patient.sync", mutation.ResourceId, ct);
        return mutation switch
        {
            SyncPatientCreate create => PrepareCreate(actor, create.Request),
            SyncPatientUpdate update => PrepareUpdate(actor, update.PatientId, update.Request),
            SyncPatientDeactivate deactivate => PrepareDeactivate(actor, deactivate),
            _ => throw new ArgumentException("invalid_patient_sync_operation")
        };
    }

    private PreparedSyncMutation PrepareCreate(Guid actor, CreatePatientRequest request)
    {
        var patient = PatientAggregate.Create(request, clock.UtcNow, ClinicToday());
        var record = patient.Record;
        var fields = Fields(new(record.FullName, record.Phone, record.DateOfBirth, record.NotesNonClinical), request.ConfirmDuplicate);
        fields.Add("clinic_number", record.ClinicNumber);
        return Prepare(actor, "patient.create", record.PatientId, 0, fields, ct => CreateCoreAsync(actor, patient, request.ConfirmDuplicate, ct));
    }

    private PreparedSyncMutation PrepareUpdate(Guid actor, Guid id, UpdatePatientRequest request)
    {
        RequireVersion(request.ExpectedRowVersion);
        var normalized = request with { Demographics = PatientRules.Normalize(request.Demographics, ClinicToday()) };
        return Prepare(actor, "patient.update", id, request.ExpectedRowVersion, Fields(normalized.Demographics, request.ConfirmDuplicate),
            ct => UpdateCoreAsync(actor, id, normalized, ct));
    }

    private PreparedSyncMutation PrepareDeactivate(Guid actor, SyncPatientDeactivate request)
    {
        RequireVersion(request.ExpectedRowVersion);
        return Prepare(actor, "patient.deactivate", request.PatientId, request.ExpectedRowVersion, new(),
            ct => DeactivateCoreAsync(actor, request.PatientId, request.ExpectedRowVersion, ct));
    }

    private PreparedSyncMutation Prepare(Guid actor, string operation, Guid id, long version, Dictionary<string, string?> fields,
        Func<CancellationToken, Task<PatientMutationResult>> apply) =>
        new(new(operation, id, version, actor, fields), ct => ApplyPreparedAsync(actor, operation, id, apply, ct));

    private async Task<SyncBusinessOutcome> ApplyPreparedAsync(Guid actor, string operation, Guid id,
        Func<CancellationToken, Task<PatientMutationResult>> apply, CancellationToken ct)
    {
        transaction.RequireActive();
        await RequireManageAsync(actor, operation, id, ct);
        var result = await apply(ct);
        return new(result.Outcome, result.Patient?.RowVersion);
    }

    private static Dictionary<string, string?> Fields(PatientDemographicsInput input, bool confirm) => new()
    {
        ["full_name"] = input.FullName,
        ["phone"] = input.Phone,
        ["date_of_birth"] = input.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["notes_non_clinical"] = input.NotesNonClinical,
        ["confirm_duplicate"] = confirm ? "true" : "false"
    };

    private static void RequireVersion(long version)
    {
        if (version <= 0) throw new ArgumentException("invalid_patient_expected_version");
    }
}
