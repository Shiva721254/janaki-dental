using Janaki.Contracts;
using Janaki.Modules.Appointments.Domain;

namespace Janaki.Modules.Appointments;

internal sealed partial class AppointmentManagementService(
    IAppointmentRepository repository,
    IPatientSummaryPort patients,
    ITreatmentCataloguePort catalogue,
    IStaffAccountManagementPort staff,
    IActivityAuditPort audit,
    IClinicClock clock,
    IClinicTransactionScope transaction) : IAppointmentManagementPort, ISyncMutationParticipant, IAppointmentOfflineReadPort
{
    public async Task<AppointmentDto?> GetAsync(Guid actorAccountId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await RequireActorAsync(actorAccountId, false, "appointment.read", appointmentId, ct);
        var record = await repository.FindAsync(appointmentId, ct);
        if (record is not null && !AppointmentPolicy.CanReadRecord(actor, record))
            await DenyAsync(actorAccountId, "appointment.read", appointmentId, ct);
        await AuditAsync(actorAccountId, "appointment.read", appointmentId, record is null ? "not_found" : "allowed", ct);
        return record is null ? null : new AppointmentAggregate(record).ToDto();
    }

    public async Task<IReadOnlyList<BookableDentistDto>> ListBookableDentistsAsync(Guid actorAccountId, CancellationToken ct)
    {
        await RequireActorAsync(actorAccountId, true, "appointment.dentists", Guid.NewGuid(), ct);
        return await staff.ListActiveDentistsAsync(ct);
    }

    public async Task<IReadOnlyList<AppointmentDto>> ListDayAsync(Guid actorAccountId, DateOnly clinicDate, CancellationToken ct)
    {
        var correlation = Guid.NewGuid();
        var actor = await RequireActorAsync(actorAccountId, false, "appointment.list", correlation, ct);
        var (start, end) = ClinicDayRange.Calculate(clinicDate, clock);
        var rows = await repository.ListAsync(start, end, AppointmentPolicy.DentistFilter(actor), ct);
        await AuditAsync(actorAccountId, "appointment.list", correlation, "allowed", ct);
        return rows.Where(row => AppointmentPolicy.CanReadRecord(actor, row)).Select(row => new AppointmentAggregate(row).ToDto()).ToArray();
    }

    public async Task<AppointmentMutationResult> CreateAsync(Guid actorAccountId, CreateAppointmentRequest request, CancellationToken ct)
    {
        await RequireActorAsync(actorAccountId, true, "appointment.create", request.AppointmentId, ct);
        var appointment = AppointmentAggregate.Create(request);
        return await transaction.ExecuteAsync(token => CreateCoreAsync(actorAccountId, appointment, token), ct);
    }

    public async Task<AppointmentMutationResult> RescheduleAsync(Guid actorAccountId, Guid appointmentId, RescheduleAppointmentRequest request, CancellationToken ct)
    {
        await RequireActorAsync(actorAccountId, true, "appointment.reschedule", appointmentId, ct);
        return await transaction.ExecuteAsync(token => RescheduleCoreAsync(actorAccountId, appointmentId, request, token), ct);
    }

    public async Task<AppointmentMutationResult> ChangeStatusAsync(Guid actorAccountId, Guid appointmentId, ChangeAppointmentStatusRequest request, CancellationToken ct)
    {
        await RequireActorAsync(actorAccountId, true, "appointment.status", appointmentId, ct);
        AppointmentRules.ValidateTerminalStatus(request.Status);
        return await transaction.ExecuteAsync(token => ChangeStatusCoreAsync(actorAccountId, appointmentId, request, token), ct);
    }

    private async Task<AppointmentMutationResult> CreateCoreAsync(Guid actor, AppointmentAggregate appointment, CancellationToken ct)
    {
        var error = await ValidateReferencesAsync(actor, appointment.Record, ct);
        if (error is not null) return await FinishAsync(actor, "appointment.create", appointment.Record.AppointmentId, new(error), ct);
        var outcome = await repository.TryInsertAsync(appointment.Record, ct);
        return await SaveOutcomeAsync(actor, "appointment.create", appointment, outcome, ct);
    }

    private async Task<AppointmentMutationResult> RescheduleCoreAsync(Guid actor, Guid id, RescheduleAppointmentRequest request, CancellationToken ct)
    {
        var record = await repository.FindAsync(id, ct);
        if (record is null) return await FinishAsync(actor, "appointment.reschedule", id, new("not_found"), ct);
        var changed = new AppointmentAggregate(record).Reschedule(request);
        if (changed is null) return await FinishAsync(actor, "appointment.reschedule", id, new("version_or_lifecycle_conflict"), ct);
        var error = await ValidateReferencesAsync(actor, changed.Record, ct);
        if (error is not null) return await FinishAsync(actor, "appointment.reschedule", id, new(error), ct);
        var outcome = await repository.TryUpdateAsync(changed.Record, request.ExpectedRowVersion, ct);
        return await SaveOutcomeAsync(actor, "appointment.reschedule", changed, outcome, ct);
    }

    private async Task<AppointmentMutationResult> ChangeStatusCoreAsync(Guid actor, Guid id, ChangeAppointmentStatusRequest request, CancellationToken ct)
    {
        var action = $"appointment.{request.Status}";
        var record = await repository.FindAsync(id, ct);
        if (record is null) return await FinishAsync(actor, action, id, new("not_found"), ct);
        var changed = new AppointmentAggregate(record).ChangeStatus(request, clock.UtcNow);
        if (changed is null) return await FinishAsync(actor, action, id, new("version_or_lifecycle_conflict"), ct);
        var outcome = await repository.TryUpdateAsync(changed.Record, request.ExpectedRowVersion, ct);
        return await SaveOutcomeAsync(actor, action, changed, outcome, ct);
    }

    private async Task<string?> ValidateReferencesAsync(Guid actor, AppointmentRecord record, CancellationToken ct)
    {
        var patient = await patients.FindForBookingAsync(actor, record.PatientId, ct);
        if (patient is not { IsActive: true }) return "invalid_patient";
        var dentist = await staff.GetAccountSummaryAsync(record.DentistAccountId, ct);
        if (!AppointmentPolicy.IsAssignableDentist(dentist)) return "invalid_dentist";
        return await ValidateTreatmentAsync(actor, record.TreatmentId, ct);
    }

    private async Task<string?> ValidateTreatmentAsync(Guid actor, Guid? id, CancellationToken ct)
    {
        if (id is null) return null;
        var treatment = await catalogue.FindForBookingAsync(actor, id.Value, ct);
        return treatment is { IsActive: true } ? null : "invalid_treatment";
    }

    private Task<AppointmentMutationResult> SaveOutcomeAsync(Guid actor, string action, AppointmentAggregate appointment, AppointmentWriteOutcome outcome, CancellationToken ct) =>
        FinishAsync(actor, action, appointment.Record.AppointmentId, MapOutcome(appointment, outcome), ct);

    private static AppointmentMutationResult MapOutcome(AppointmentAggregate appointment, AppointmentWriteOutcome outcome) => outcome switch
    {
        AppointmentWriteOutcome.Applied => new("accepted", appointment.ToDto()),
        AppointmentWriteOutcome.ChairConflict => new("chair_conflict", ChairConflict: new(appointment.Record.ChairNumber, appointment.Record.StartUtc, appointment.Record.EndUtc)),
        AppointmentWriteOutcome.VersionConflict => new("version_conflict"),
        _ => throw new InvalidOperationException("Unsupported appointment write outcome.")
    };

    private async Task<AppointmentMutationResult> FinishAsync(Guid actor, string action, Guid id, AppointmentMutationResult result, CancellationToken ct)
    {
        await AuditAsync(actor, action, id, result.Outcome, ct);
        return result;
    }

    private async Task<StaffAccountSummaryDto> RequireActorAsync(Guid actor, bool write, string action, Guid id, CancellationToken ct)
    {
        var account = await staff.GetAccountSummaryAsync(actor, ct);
        if (write ? !AppointmentPolicy.CanWrite(account) : !AppointmentPolicy.CanRead(account))
            await DenyAsync(actor, action, id, ct);
        return account!;
    }

    private async Task DenyAsync(Guid actor, string action, Guid id, CancellationToken ct)
    {
        await AuditAsync(actor, action, id, "denied", ct);
        throw new UnauthorizedAccessException("appointment_access_denied");
    }

    private Task AuditAsync(Guid actor, string action, Guid id, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actor == Guid.Empty ? null : actor, action, "appointment", id.ToString("D"), outcome, ct);
}
