using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public enum AppointmentReceptionIntent { OpenAgenda, PrepareReschedule }

public sealed record AppointmentReceptionSelection(DateOnly Day, TimeOnly ReviewTime, string Queue,
    Appointment Row, AppointmentReceptionIntent Intent);

// Read-only gate: a reception handover action can only use an exact current fictional row.
public static class AppointmentReceptionSelector
{
    public static Appointment? Resolve(IAppointmentReceptionReader reader, DateOnly agendaDay, AppointmentReceptionSelection? selection)
    {
        if (selection?.Row is null || selection.Day != agendaDay || selection.Row.Day != agendaDay || !Allowed(selection))
            return null;
        var summary = reader.Read(agendaDay, selection.ReviewTime);
        if (summary is null || summary.Day != agendaDay || summary.ReviewTime != selection.ReviewTime)
            return null;
        var matches = Rows(summary, selection.Queue).Where(row => row.Id == selection.Row.Id).Take(2).ToArray();
        return matches.Length == 1 && ReferenceEquals(matches[0], selection.Row) ? matches[0] : null;
    }

    private static bool Allowed(AppointmentReceptionSelection selection) => selection.Intent switch
    {
        AppointmentReceptionIntent.OpenAgenda => MatchesQueue(selection),
        AppointmentReceptionIntent.PrepareReschedule => MatchesQueue(selection) && selection.Row.Status == AppointmentStatus.Scheduled,
        _ => false
    };

    private static bool MatchesQueue(AppointmentReceptionSelection selection) => selection.Queue switch
    {
        "due" or "upcoming" => selection.Row.Status == AppointmentStatus.Scheduled,
        "checkedin" => selection.Row.Status == AppointmentStatus.CheckedIn,
        _ => false
    };

    private static IReadOnlyList<Appointment> Rows(AppointmentReceptionSummary summary, string kind) => kind switch
    {
        "due" => summary.ScheduledDue,
        "upcoming" => summary.Upcoming,
        "checkedin" => summary.CheckedIn,
        _ => Array.Empty<Appointment>()
    };
}


