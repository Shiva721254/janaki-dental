using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentV10Checks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;

    public static int Run() => SeedSummary() + EmptyAndInvalidDay() + OverlapAndBounds() + FullDay() + CancellationAndReset()
        + ConfirmedStatusAndBooking() + RescheduleAcrossDays() + WaitingDoesNotOccupy() + AmbiguousReader();

    private static int SeedSummary()
    {
        var service = NewService();
        var summary = new AppointmentDayUtilizationReader(service).GetDay(Day)!;
        return Check(summary.Day == Day && summary.Scheduled == 2 && summary.CheckedIn == 1 && summary.Completed == 1 && summary.Cancelled == 0, "seed status counts")
            + Check(summary.Chairs.Select(chair => chair.Chair).SequenceEqual([1, 2]), "deterministic chair order")
            + Check(summary.Chairs[0].BookedMinutes == 95 && summary.Chairs[0].AvailableMinutes == 385, "chair one capacity")
            + Check(summary.Chairs[1].BookedMinutes == 45 && summary.Chairs[1].AvailableMinutes == 435, "chair two capacity")
            + Check(summary.Chairs[0].FreeWindows.SequenceEqual([Window(9, 30, 9, 45), Window(10, 30, 13, 0), Window(13, 20, 17, 0)]), "continuous chair one windows")
            + Check(summary.Chairs[1].FreeWindows.SequenceEqual([Window(9, 0, 10, 0), Window(10, 45, 17, 0)]), "continuous chair two windows")
            + Check(service.GetHistory().Count == 4, "read-only seed snapshot");
    }

    private static int EmptyAndInvalidDay()
    {
        var fixture = new FixtureReader([]);
        var reader = new AppointmentDayUtilizationReader(fixture);
        var empty = reader.GetDay(Day.AddDays(1))!;
        return Check(empty.Day == Day.AddDays(1) && empty.Scheduled == 0 && empty.CheckedIn == 0 && empty.Completed == 0 && empty.Cancelled == 0, "empty status counts")
            + Check(empty.Chairs.All(chair => chair.BookedMinutes == 0 && chair.AvailableMinutes == 480 && chair.FreeWindows.SequenceEqual([Window(9, 0, 17, 0)])), "both chairs wholly open")
            + Check(reader.GetDay(Day.AddDays(-1)) is null && reader.GetDay(Day.AddDays(3)) is null, "non-demo days denied")
            + Check(fixture.Requests == 1, "invalid days do not call agenda reader");
    }

    private static int OverlapAndBounds()
    {
        var rows = new[] { Row("LAB-10", 9, 0, 60), Row("LAB-11", 9, 30, 60), Row("LAB-12", 10, 30, 30),
            Row("LAB-13", 12, 0, 30) with { Status = AppointmentStatus.Cancelled }, Row("LAB-14", 9, 0, 60) with { Day = Day.AddDays(1) },
            Row("LAB-15", 16, 50, 30), Row("LAB-16", 9, 0, 30) with { Chair = 3 } };
        var summary = new AppointmentDayUtilizationReader(new FixtureReader(rows)).GetDay(Day)!;
        return Check(summary.Scheduled == 3 && summary.Cancelled == 1, "exact day and valid fixture rows only")
            + Check(summary.Chairs[0].BookedMinutes == 120 && summary.Chairs[0].AvailableMinutes == 360, "overlap not double-counted, adjacency continuous")
            + Check(summary.Chairs[0].FreeWindows.SequenceEqual([Window(11, 0, 17, 0)]), "coalesced open window excludes occupied time")
            + Check(summary.Chairs[1].BookedMinutes == 0, "invalid chair excluded");
    }

    private static int FullDay()
    {
        var rows = new[] { Row("LAB-10", 9, 0, 120), Row("LAB-11", 11, 0, 120), Row("LAB-12", 13, 0, 120), Row("LAB-13", 15, 0, 120) };
        var chair = new AppointmentDayUtilizationReader(new FixtureReader(rows)).GetDay(Day)!.Chairs[0];
        return Check(chair.OpenMinutes == 480 && chair.BookedMinutes == 480 && chair.AvailableMinutes == 0, "bounded full utilization")
            + Check(chair.FreeWindows.Count == 0, "no free window when full");
    }

    private static int CancellationAndReset()
    {
        var service = NewService();
        var reader = new AppointmentDayUtilizationReader(service);
        var before = reader.GetDay(Day)!;
        var count = Check(service.Cancel(service.GetDay(Day).Single(row => row.Id == "LAB-04")).IsSuccess, "confirmed cancellation") + CancelledSummary(reader);
        service.Reset();
        var restored = reader.GetDay(Day)!;
        return count + Check(restored.Scheduled == 2 && restored.Cancelled == 0 && restored.Chairs[0].BookedMinutes == 95, "reset restores seed snapshot")
            + Check(before.Chairs[0].BookedMinutes == 95 && before.Cancelled == 0, "previous snapshot unchanged");
    }

    private static int CancelledSummary(AppointmentDayUtilizationReader reader)
    {
        var after = reader.GetDay(Day)!;
        return Check(after.Scheduled == 1 && after.Cancelled == 1, "cancelled status counted")
            + Check(after.Chairs[0].BookedMinutes == 75 && after.Chairs[0].AvailableMinutes == 405, "cancelled releases twenty minutes")
            + Check(after.Chairs[0].FreeWindows.SequenceEqual([Window(9, 30, 9, 45), Window(10, 30, 17, 0)]), "released window merges adjacent free time");
    }

    private static int ConfirmedStatusAndBooking()
    {
        var service = NewService();
        var reader = new AppointmentDayUtilizationReader(service);
        var count = Check(service.ChangeStatus("LAB-02", AppointmentStatus.CheckedIn).IsSuccess && service.ChangeStatus("LAB-02", AppointmentStatus.Completed).IsSuccess, "confirmed transitions");
        var completed = reader.GetDay(Day)!;
        count += Check(completed.Completed == 2 && completed.CheckedIn == 1 && completed.Chairs[0].BookedMinutes == 95, "check-in and completion keep occupied time");
        var draft = new AppointmentDraft(Day, new(16, 0), 30, "JD-1001", "T01", 2);
        return count + Check(service.ScheduleNext(draft).IsSuccess, "confirmed booking") + ConfirmedBookingSummary(service, reader, draft);
    }

    private static int ConfirmedBookingSummary(AppointmentService service, AppointmentDayUtilizationReader reader, AppointmentDraft draft)
    {
        var summary = reader.GetDay(Day)!;
        return Check(summary.Scheduled == 2 && summary.Chairs[1].BookedMinutes == 75 && summary.Chairs[1].AvailableMinutes == 405, "booking occupies chair minutes")
            + Check(!service.ScheduleNext(draft with { PatientId = "JD-1002" }).IsSuccess, "conflict rejected")
            + Check(reader.GetDay(Day)!.Chairs[1].BookedMinutes == 75 && service.GetHistory().Count == 7, "rejected booking does not mutate utilization or history");
    }

    private static int RescheduleAcrossDays()
    {
        var service = NewService();
        var reader = new AppointmentDayUtilizationReader(service);
        var row = service.GetDay(Day).Single(item => item.Id == "LAB-02");
        var draft = new AppointmentDraft(Day.AddDays(1), new(10, 0), 45, row.PatientId, row.TreatmentId, 2);
        return Check(service.RescheduleReviewed(row, draft).IsSuccess, "confirmed cross-day reschedule")
            + Check(reader.GetDay(Day)!.Chairs[0].BookedMinutes == 50 && reader.GetDay(Day)!.Scheduled == 1, "old chair and day release")
            + Check(reader.GetDay(Day.AddDays(1))!.Chairs[1].BookedMinutes == 45 && reader.GetDay(Day.AddDays(1))!.Scheduled == 1, "new chair and day occupy")
            + Check(reader.GetDay(Day.AddDays(2))!.Chairs.All(chair => chair.AvailableMinutes == 480), "third day unaffected");
    }

    private static int WaitingDoesNotOccupy()
    {
        var service = NewService();
        var reader = new AppointmentDayUtilizationReader(service);
        var waiting = new WaitingListService(new InMemoryWaitingListRepository(), new FixtureAppointmentPatientDirectory());
        var added = waiting.Add(Day, "JD-1001", "T01");
        var summary = reader.GetDay(Day)!;
        return Check(added == WaitingListResult.Added && waiting.GetDay(Day).Count == 1, "fictional waiting request")
            + Check(summary.Chairs[0].BookedMinutes == 95 && summary.Scheduled == 2 && service.GetHistory().Count == 4, "waiting request occupies no time and records no event");
    }

    private static int AmbiguousReader()
    {
        var valid = Row("LAB-10", 9, 0, 30);
        var duplicate = Row("LAB-11", 10, 0, 30);
        var rows = new[] { valid, duplicate, duplicate with { Chair = 3 }, Row("BAD", 12, 0, 30),
            Row("LAB-12", 13, 0, 30) with { Status = (AppointmentStatus)99 }, valid with { Day = Day.AddDays(1) } };
        var fixture = new FixtureReader(rows);
        var summary = new AppointmentDayUtilizationReader(fixture).GetDay(Day)!;
        return Check(summary.Scheduled == 1 && summary.CheckedIn == 0 && summary.Completed == 0 && summary.Cancelled == 0, "ambiguous and malformed rows excluded")
            + Check(summary.Chairs[0].BookedMinutes == 30 && summary.Chairs[1].BookedMinutes == 0, "only unambiguous exact-day row occupies time")
            + Check(fixture.Requests == 1, "utilization reads exactly one snapshot");
    }

    private static AppointmentService NewService() => new(new InMemoryAppointmentRepository());
    private static Appointment Row(string id, int hour, int minute, int duration) => new(id, Day, new(hour, minute), duration, "JD-1001", "T01", 1, AppointmentStatus.Scheduled);
    private static ChairFreeWindow Window(int fromHour, int fromMinute, int toHour, int toMinute) => new(new(fromHour, fromMinute), new(toHour, toMinute));
    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V10 check failed: {label}");

    private sealed class FixtureReader(IReadOnlyList<Appointment> rows) : IAppointmentAgendaReader
    {
        public int Requests { get; private set; }
        public IReadOnlyList<Appointment> GetDay(DateOnly day)
        {
            Requests++;
            return rows;
        }
    }
}

