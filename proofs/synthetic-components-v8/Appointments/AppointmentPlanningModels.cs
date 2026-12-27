using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed record ChairAvailability(int Chair, bool Available);

internal static class AppointmentAgendaFilter
{
    public static IReadOnlyList<Appointment> Apply(IEnumerable<Appointment> rows, string status, string chair) =>
        Array.AsReadOnly(rows.Where(row => MatchesStatus(row, status) && MatchesChair(row, chair)).ToArray());

    private static bool MatchesStatus(Appointment row, string status) => status == "All" || row.Status.ToString() == status;
    private static bool MatchesChair(Appointment row, string chair) => chair == "All" || row.Chair.ToString(CultureInfo.InvariantCulture) == chair;
}
