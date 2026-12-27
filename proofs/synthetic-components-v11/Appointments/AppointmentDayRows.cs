using System;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentDayRows
{
    public static Appointment[] Read(IAppointmentAgendaReader agenda, DateOnly day) =>
        agenda.GetDay(day).Where(row => row.Day == day && AppointmentRules.IsValidId(row.Id))
            .GroupBy(row => row.Id, StringComparer.Ordinal).Where(group => group.Count() == 1)
            .Select(group => group.Single()).Where(IsDayRow).ToArray();

    private static bool IsDayRow(Appointment row) => row.Chair is 1 or 2
        && Enum.IsDefined(row.Status) && AppointmentRules.ValidSlot(row.Start, row.DurationMinutes);
}
