using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed record ChairFreeWindow(TimeOnly Start, TimeOnly End);

public sealed record ChairDayUtilization(int Chair, int OpenMinutes, int BookedMinutes,
    IReadOnlyList<ChairFreeWindow> FreeWindows)
{
    public int AvailableMinutes => OpenMinutes - BookedMinutes;
}

public sealed record AppointmentDayUtilization(DateOnly Day, int Scheduled, int CheckedIn, int Completed, int Cancelled,
    IReadOnlyList<ChairDayUtilization> Chairs);

public interface IAppointmentDayUtilizationReader
{
    AppointmentDayUtilization? GetDay(DateOnly day);
}

// Read-only synthetic projection from the current agenda, independent of filters or drafts.
public sealed class AppointmentDayUtilizationReader(IAppointmentAgendaReader agenda) : IAppointmentDayUtilizationReader
{
    private const int IntervalMinutes = 5;
    private static int DayMinutes => (int)(AppointmentRules.Closes - AppointmentRules.Opens).TotalMinutes;

    public AppointmentDayUtilization? GetDay(DateOnly day)
    {
        if (!AppointmentFixture.IsDemoDay(day))
            return null;
        var rows = UniqueDayRows(day);
        return new(day, Count(rows, AppointmentStatus.Scheduled), Count(rows, AppointmentStatus.CheckedIn),
            Count(rows, AppointmentStatus.Completed), Count(rows, AppointmentStatus.Cancelled),
            Array.AsReadOnly(new[] { Chair(1, day, rows), Chair(2, day, rows) }));
    }

    private Appointment[] UniqueDayRows(DateOnly day) =>
        agenda.GetDay(day).Where(row => row.Day == day && AppointmentRules.IsValidId(row.Id))
            .GroupBy(row => row.Id, StringComparer.Ordinal).Where(group => group.Count() == 1)
            .Select(group => group.Single()).Where(IsDayRow).ToArray();

    private static bool IsDayRow(Appointment row) => row.Chair is 1 or 2
        && Enum.IsDefined(row.Status) && AppointmentRules.ValidSlot(row.Start, row.DurationMinutes);

    private static int Count(IEnumerable<Appointment> rows, AppointmentStatus status) => rows.Count(row => row.Status == status);

    private static ChairDayUtilization Chair(int chair, DateOnly day, IReadOnlyList<Appointment> rows)
    {
        var occupied = Enumerable.Range(0, DayMinutes / IntervalMinutes).Select(index => Occupied(rows, chair, day, index)).ToArray();
        return new(chair, DayMinutes, occupied.Count(slot => slot) * IntervalMinutes, Array.AsReadOnly(FreeWindows(occupied)));
    }

    private static bool Occupied(IReadOnlyList<Appointment> rows, int chair, DateOnly day, int index) =>
        rows.Any(row => row.Chair == chair && AppointmentRules.Occupies(row, day, SlotTime(index), SlotTime(index + 1)));

    private static TimeOnly SlotTime(int index) => AppointmentRules.Opens.AddMinutes(index * IntervalMinutes);

    private static ChairFreeWindow[] FreeWindows(bool[] occupied) => Enumerable.Range(0, occupied.Length)
        .Where(index => !occupied[index] && (index == 0 || occupied[index - 1]))
        .Select(index => new ChairFreeWindow(SlotTime(index), SlotTime(index + FreeLength(occupied, index)))).ToArray();

    private static int FreeLength(bool[] occupied, int start) => Enumerable.Range(start, occupied.Length - start)
        .TakeWhile(index => !occupied[index]).Count();
}

