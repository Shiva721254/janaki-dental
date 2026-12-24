using Janaki.Contracts;
using Janaki.Modules.Appointments.Domain;

namespace Janaki.Modules.Appointments;

internal sealed partial class AppointmentManagementService
{
    public async Task<IReadOnlyList<AppointmentDto>> ReadOfflineScheduleAsync(Guid actorId, DateOnly firstDay, CancellationToken ct)
    {
        transaction.RequireActive();
        var correlation = Guid.NewGuid();
        var actor = await RequireActorAsync(actorId, false, "appointment.list", correlation, ct);
        var (start, _) = ClinicDayRange.Calculate(firstDay, clock);
        var (_, end) = ClinicDayRange.Calculate(firstDay.AddDays(OfflineCopyPolicy.ScheduleDays - 1), clock);
        var rows = await repository.ListAsync(start, end, AppointmentPolicy.DentistFilter(actor), ct, OfflineCopyPolicy.MaximumRecords + 1);
        if (rows.Count > OfflineCopyPolicy.MaximumRecords) throw new OfflineCopyLimitException();
        await AuditAsync(actorId, "appointment.list", correlation, "allowed", ct);
        return rows.Where(row => AppointmentPolicy.CanReadRecord(actor, row)).Select(row => new AppointmentAggregate(row).ToDto()).ToArray();
    }
}
