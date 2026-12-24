using System.Globalization;
using Janaki.Contracts;
using Janaki.Modules.Appointments.Domain;

namespace Janaki.Modules.Appointments;

internal sealed partial class AppointmentManagementService
{
    public bool Supports(OfflineMutation mutation) => mutation is SyncAppointmentCreate or SyncAppointmentReschedule or SyncAppointmentStatus;

    public async Task<PreparedSyncMutation> PrepareAsync(Guid actor, OfflineMutation mutation, CancellationToken ct)
    {
        transaction.RequireActive();
        if (mutation.ResourceId == Guid.Empty || !Supports(mutation)) throw new ArgumentException("invalid_appointment_sync_operation");
        await RequireActorAsync(actor, true, "appointment.sync", mutation.ResourceId, ct);
        return mutation switch
        {
            SyncAppointmentCreate create => PrepareCreate(actor, create.Request),
            SyncAppointmentReschedule reschedule => PrepareReschedule(actor, reschedule.AppointmentId, reschedule.Request),
            SyncAppointmentStatus status => PrepareStatus(actor, status.AppointmentId, status.Request),
            _ => throw new ArgumentException("invalid_appointment_sync_operation")
        };
    }

    private PreparedSyncMutation PrepareCreate(Guid actor, CreateAppointmentRequest request)
    {
        var appointment = AppointmentAggregate.Create(request);
        var fields = SlotFields(AppointmentRules.NormalizeSlot(request.Slot));
        fields.Add("patient_id", request.PatientId.ToString("D"));
        return Prepare(actor, "appointment.create", request.AppointmentId, 0, fields, ct => CreateCoreAsync(actor, appointment, ct));
    }

    private PreparedSyncMutation PrepareReschedule(Guid actor, Guid id, RescheduleAppointmentRequest request)
    {
        RequireVersion(request.ExpectedRowVersion);
        var normalized = request with { Slot = AppointmentRules.NormalizeSlot(request.Slot) };
        return Prepare(actor, "appointment.reschedule", id, request.ExpectedRowVersion, SlotFields(normalized.Slot),
            ct => RescheduleCoreAsync(actor, id, normalized, ct));
    }

    private PreparedSyncMutation PrepareStatus(Guid actor, Guid id, ChangeAppointmentStatusRequest request)
    {
        RequireVersion(request.ExpectedRowVersion);
        AppointmentRules.ValidateTerminalStatus(request.Status);
        return Prepare(actor, "appointment.status", id, request.ExpectedRowVersion, new() { ["status"] = request.Status },
            ct => ChangeStatusCoreAsync(actor, id, request, ct));
    }

    private PreparedSyncMutation Prepare(Guid actor, string operation, Guid id, long version, Dictionary<string, string?> fields,
        Func<CancellationToken, Task<AppointmentMutationResult>> apply) =>
        new(new(operation, id, version, actor, fields), ct => ApplyPreparedAsync(actor, operation, id, apply, ct));

    private async Task<SyncBusinessOutcome> ApplyPreparedAsync(Guid actor, string operation, Guid id,
        Func<CancellationToken, Task<AppointmentMutationResult>> apply, CancellationToken ct)
    {
        transaction.RequireActive();
        await RequireActorAsync(actor, true, operation, id, ct);
        var result = await apply(ct);
        return new(result.Outcome, result.Appointment?.RowVersion);
    }

    private static Dictionary<string, string?> SlotFields(AppointmentSlot slot) => new()
    {
        ["dentist_account_id"] = slot.DentistAccountId.ToString("D"),
        ["treatment_id"] = slot.TreatmentId?.ToString("D"),
        ["chair_number"] = slot.ChairNumber.ToString(CultureInfo.InvariantCulture),
        ["start_utc"] = slot.StartUtc.ToString("O", CultureInfo.InvariantCulture),
        ["end_utc"] = slot.EndUtc.ToString("O", CultureInfo.InvariantCulture)
    };

    private static void RequireVersion(long version)
    {
        if (version <= 0) throw new ArgumentException("invalid_appointment_expected_version");
    }
}
