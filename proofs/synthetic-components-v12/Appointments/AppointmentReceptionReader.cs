using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed record AppointmentReceptionSummary(DateOnly Day, TimeOnly ReviewTime,
    IReadOnlyList<Appointment> ScheduledDue, IReadOnlyList<Appointment> Upcoming, IReadOnlyList<Appointment> CheckedIn);

public interface IAppointmentReceptionReader
{
    AppointmentReceptionSummary? Read(DateOnly day, TimeOnly reviewTime);
}

// Fictional reception handover. Review time is selected by the user, never a real clock or timer.
public sealed class AppointmentReceptionReader(IAppointmentAgendaReader agenda) : IAppointmentReceptionReader
{
    public AppointmentReceptionSummary? Read(DateOnly day, TimeOnly reviewTime)
    {
        if (!AppointmentFixture.IsDemoDay(day) || !ValidReviewTime(reviewTime))
            return null;
        var rows = AppointmentDayRows.Read(agenda, day);
        var scheduled = rows.Where(row => row.Status == AppointmentStatus.Scheduled).ToArray();
        return new(day, reviewTime, Ordered(scheduled.Where(row => row.Start <= reviewTime)),
            Ordered(scheduled.Where(row => row.Start > reviewTime)),
            Ordered(rows.Where(row => row.Status == AppointmentStatus.CheckedIn)));
    }

    private static bool ValidReviewTime(TimeOnly time) => time >= AppointmentRules.Opens && time <= AppointmentRules.Closes
        && time.Ticks % TimeSpan.FromMinutes(5).Ticks == 0;

    private static ReadOnlyCollection<Appointment> Ordered(IEnumerable<Appointment> rows) => Array.AsReadOnly(rows
        .OrderBy(row => row.Start).ThenBy(row => row.Chair).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray());
}
