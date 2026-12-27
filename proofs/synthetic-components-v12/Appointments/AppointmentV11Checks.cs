using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public static class AppointmentV11Checks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;

    public static int Run() => SeedQueues() + DayAndTimeBounds() + Lifecycle() + StaleAfterReschedule()
        + StaleAfterReset() + InvalidTransitions() + AmbiguousReader();

    private static int SeedQueues()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var summary = reader.Read(Day, new(9, 45))!;
        return Check(summary.Day == Day && summary.ReviewTime == new TimeOnly(9, 45), "exact review snapshot")
            + Check(Ids(summary.ScheduledDue).SequenceEqual(["LAB-02"]), "scheduled start at exact review time is due")
            + Check(Ids(summary.Upcoming).SequenceEqual(["LAB-04"]), "future scheduled queue")
            + Check(Ids(summary.CheckedIn).SequenceEqual(["LAB-03"]), "checked-in visits separate")
            + Check(Ids(reader.Read(Day, new(17, 0))!.ScheduledDue).SequenceEqual(["LAB-02", "LAB-04"]), "closing-time chronological queue")
            + Check(service.GetHistory().Count == 4, "reception projection read-only");
    }

    private static int DayAndTimeBounds()
    {
        var fixture = new FixtureReader([]);
        var reader = new AppointmentReceptionReader(fixture);
        var empty = reader.Read(Day.AddDays(1), new(9, 0))!;
        return Check(empty.ScheduledDue.Count == 0 && empty.Upcoming.Count == 0 && empty.CheckedIn.Count == 0, "empty fictional day")
            + Check(reader.Read(Day.AddDays(-1), new(9, 0)) is null && reader.Read(Day.AddDays(3), new(9, 0)) is null, "non-demo days denied")
            + Check(reader.Read(Day, new(8, 55)) is null && reader.Read(Day, new(17, 5)) is null, "review outside opening bounds denied")
            + Check(reader.Read(Day, new(9, 1)) is null && reader.Read(Day, new(9, 0, 1)) is null, "review time granularity")
            + Check(fixture.Requests == 1, "invalid review never reads agenda");
    }

    private static int Lifecycle()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var before = reader.Read(Day, new(10, 0))!;
        var arrival = service.ChangeStatusReviewed(Row(service, "LAB-02"), AppointmentStatus.CheckedIn);
        var checkedIn = reader.Read(Day, new(10, 0))!;
        return Check(arrival.IsSuccess, "checked-in exact row") + Check(before.ScheduledDue.Count == 1, "old handover immutable")
            + Check(checkedIn.ScheduledDue.Count == 0 && Ids(checkedIn.CheckedIn).SequenceEqual(["LAB-02", "LAB-03"]), "arrival transfers queue")
            + Check(service.ChangeStatusReviewed(arrival.Value, AppointmentStatus.Completed).IsSuccess, "completed exact row")
            + CompletedAndCancelled(service, reader);
    }

    private static int CompletedAndCancelled(AppointmentService service, AppointmentReceptionReader reader)
    {
        var after = reader.Read(Day, new(10, 0))!;
        var cancelled = service.Cancel(Row(service, "LAB-04"));
        var latest = reader.Read(Day, new(10, 0))!;
        return Check(Ids(after.CheckedIn).SequenceEqual(["LAB-03"]), "completed disappears from reception queue")
            + Check(cancelled.IsSuccess && latest.Upcoming.Count == 0, "cancelled disappears from reception queue")
            + Check(service.GetHistory().Count == 7 && service.GetHistory()[0].Current.Status == AppointmentStatus.Cancelled, "confirmed changes record history");
    }

    private static int StaleAfterReschedule()
    {
        var service = NewService();
        var original = Row(service, "LAB-02");
        var rescheduled = service.RescheduleReviewed(original, Draft(original, new(15, 0)));
        var reverted = service.RescheduleReviewed(rescheduled.Value!, Draft(original, original.Start));
        var snapshot = service.GetHistory();
        return Check(rescheduled.IsSuccess && reverted.IsSuccess && reverted.Value == original, "row returns to same field values")
            + Check(service.ChangeStatusReviewed(original, AppointmentStatus.CheckedIn).Error == AppointmentError.StaleWrite, "old exact row stale despite matching values")
            + Check(service.Cancel(original).Error == AppointmentError.StaleWrite, "old cancellation stale despite matching values")
            + Check(service.GetHistory().SequenceEqual(snapshot) && Row(service, "LAB-02").Status == AppointmentStatus.Scheduled, "stale reviews append no history");
    }

    private static int StaleAfterReset()
    {
        var service = NewService();
        var original = Row(service, "LAB-02");
        service.Reset();
        var fresh = Row(service, "LAB-02");
        return Check(original == fresh && !ReferenceEquals(original, fresh), "reset produces new equal fictional row")
            + Check(service.ChangeStatusReviewed(original, AppointmentStatus.CheckedIn).Error == AppointmentError.StaleWrite, "previous reset arrival rejected")
            + Check(service.Cancel(original).Error == AppointmentError.StaleWrite && service.GetHistory().Count == 4, "previous reset cancellation rejected without history")
            + Check(service.ChangeStatusReviewed(fresh, AppointmentStatus.CheckedIn).IsSuccess, "fresh row eligible");
    }

    private static int InvalidTransitions()
    {
        var service = NewService();
        var scheduled = Row(service, "LAB-02");
        return Check(service.ChangeStatusReviewed(null, AppointmentStatus.CheckedIn).Error == AppointmentError.InvalidId, "null review denied")
            + Check(service.ChangeStatusReviewed(scheduled with { }, AppointmentStatus.CheckedIn).Error == AppointmentError.StaleWrite, "detached equal row rejected")
            + Check(service.ChangeStatusReviewed(scheduled, AppointmentStatus.Completed).Error == AppointmentError.InvalidStatusTransition, "scheduled cannot complete directly")
            + Check(service.ChangeStatusReviewed(scheduled, (AppointmentStatus)999).Error == AppointmentError.InvalidStatusTransition, "unknown status denied")
            + Check(service.GetHistory().Count == 4 && ReferenceEquals(scheduled, Row(service, "LAB-02")), "invalid changes are nonmutating");
    }

    private static int AmbiguousReader()
    {
        var valid = AppointmentFixture.CreateSeed().Single(row => row.Id == "LAB-02");
        var duplicate = valid with { Id = "LAB-13" };
        var rows = new[] { duplicate, duplicate with { Chair = 3 }, valid, valid with { Day = Day.AddDays(1) },
            valid with { Id = "BAD" }, valid with { Id = "LAB-14", DurationMinutes = 0 } };
        var fixture = new FixtureReader(rows);
        var summary = new AppointmentReceptionReader(fixture).Read(Day, new(10, 0))!;
        return Check(Ids(summary.ScheduledDue).SequenceEqual(["LAB-02"]), "ambiguous and malformed rows excluded")
            + Check(summary.CheckedIn.Count == 0 && summary.Upcoming.Count == 0 && fixture.Requests == 1, "only one exact snapshot read");
    }

    private static AppointmentService NewService() => new(new InMemoryAppointmentRepository());
    private static Appointment Row(AppointmentService service, string id) => service.GetDay(Day).Single(row => row.Id == id);
    private static IEnumerable<string> Ids(IEnumerable<Appointment> rows) => rows.Select(row => row.Id);
    private static AppointmentDraft Draft(Appointment row, TimeOnly start) => new(row.Day, start, row.DurationMinutes, row.PatientId, row.TreatmentId, row.Chair);
    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V11 check failed: {label}");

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
