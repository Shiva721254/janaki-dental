using System;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public static class AppointmentV12Checks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;
    private static readonly TimeOnly ReviewTime = new(9, 45);

    public static int Run() => ValidSelections() + InvalidSelections() + StaleSelections() + LifecycleSelections()
        + PrepareAndConfirm() + ConflictingDraft() + AmbiguousReader();

    private static int ValidSelections()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var summary = reader.Read(Day, ReviewTime)!;
        var due = Selection(summary.ScheduledDue.Single(), "due");
        var future = Selection(summary.Upcoming.Single(), "upcoming");
        var checkedIn = Selection(summary.CheckedIn.Single(), "checkedin");
        return Check(ReferenceEquals(Resolve(reader, due), due.Row), "scheduled due opens exact row")
            + Check(ReferenceEquals(Resolve(reader, future), future.Row), "future scheduled opens exact row")
            + Check(ReferenceEquals(Resolve(reader, checkedIn), checkedIn.Row), "checked-in opens exact row")
            + Check(service.GetHistory().Count == 4, "opening reception items makes no changes");
    }

    private static int InvalidSelections()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var selected = Selection(Row(service, "LAB-02"), "due");
        return Check(Resolve(reader, null) is null && Resolve(reader, selected with { Queue = "other" }) is null, "missing or unknown queue denied")
            + Check(Resolve(reader, selected with { Queue = "upcoming" }) is null, "wrong queue denied")
            + Check(Resolve(reader, selected with { Day = Day.AddDays(1) }) is null, "wrong review day denied")
            + Check(Resolve(reader, selected with { ReviewTime = new(8, 55) }) is null, "invalid review time denied")
            + Check(Resolve(reader, selected with { Intent = (AppointmentReceptionIntent)42 }) is null, "unknown intent denied")
            + Check(Resolve(reader, selected with { Row = selected.Row with { Day = Day.AddDays(1) } }) is null, "wrong row day denied")
            + Check(service.GetHistory().Count == 4, "invalid selection does not mutate history");
    }

    private static int StaleSelections()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var original = Selection(Row(service, "LAB-02"), "due");
        var detached = original with { Row = original.Row with { } };
        var moved = service.RescheduleReviewed(original.Row, Draft(original.Row, new(15, 0)));
        var restored = service.RescheduleReviewed(moved.Value!, Draft(original.Row, original.Row.Start));
        return Check(Resolve(reader, detached) is null, "detached copy rejected")
            + Check(moved.IsSuccess && restored.IsSuccess && Resolve(reader, original) is null, "restored values still stale")
            + Check(ReferenceEquals(Resolve(reader, original with { Row = restored.Value! }), restored.Value), "fresh exact review accepted")
            + ResetCheck(service, reader, original with { Row = restored.Value! });
    }

    private static int ResetCheck(AppointmentService service, AppointmentReceptionReader reader, AppointmentReceptionSelection before)
    {
        service.Reset();
        var fresh = Row(service, before.Row.Id);
        return Check(Resolve(reader, before) is null && ReferenceEquals(Resolve(reader, before with { Row = fresh }), fresh), "reset produces new exact snapshot")
            + Check(service.GetHistory().Count == 4, "review never adds reset history");
    }

    private static int LifecycleSelections()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var before = Selection(Row(service, "LAB-02"), "due");
        var arrival = service.ChangeStatusReviewed(before.Row, AppointmentStatus.CheckedIn);
        var after = Selection(arrival.Value!, "checkedin");
        return Check(arrival.IsSuccess && Resolve(reader, before) is null, "old due selection denied after check-in")
            + Check(ReferenceEquals(Resolve(reader, after), arrival.Value), "new checked-in selection opens")
            + Check(Resolve(reader, after with { Intent = AppointmentReceptionIntent.PrepareReschedule }) is null, "checked-in cannot prepare reschedule")
            + CompletedAndCancelled(service, reader, after);
    }

    private static int CompletedAndCancelled(AppointmentService service, AppointmentReceptionReader reader, AppointmentReceptionSelection checkedIn)
    {
        var completed = service.ChangeStatusReviewed(checkedIn.Row, AppointmentStatus.Completed);
        var upcoming = Selection(Row(service, "LAB-04"), "upcoming");
        var cancelled = service.Cancel(upcoming.Row);
        return Check(completed.IsSuccess && Resolve(reader, checkedIn) is null, "completion removes reception item")
            + Check(cancelled.IsSuccess && Resolve(reader, upcoming) is null, "cancellation removes reception item")
            + Check(service.GetHistory().Count == 7, "only explicit lifecycle changes persist");
    }

    private static int PrepareAndConfirm()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var selected = Selection(Row(service, "LAB-02"), "due") with { Intent = AppointmentReceptionIntent.PrepareReschedule };
        var editor = new AppointmentEditorState();
        var current = Resolve(reader, selected);
        return Check(current is not null && editor.TryBegin(current), "prepare exact reception row")
            + Check(service.GetHistory().Count == 4 && editor.Original == selected.Row, "prepare is not a booking")
            + ConfirmEditor(service, reader, editor, selected);
    }

    private static int ConfirmEditor(AppointmentService service, AppointmentReceptionReader reader, AppointmentEditorState editor, AppointmentReceptionSelection original)
    {
        editor.StartTime = "15:00";
        var previewed = editor.TryPreview();
        var confirmed = service.RescheduleReviewed(editor.Original!, editor.Preview);
        var after = reader.Read(Day, ReviewTime)!;
        return Check(previewed && confirmed.IsSuccess && confirmed.Value!.Start == new TimeOnly(15, 0), "confirmed reviewed reschedule")
            + Check(Resolve(reader, original) is null && after.Upcoming.Any(row => row.Id == original.Row.Id), "reception queue reflects confirmed change")
            + Check(service.GetHistory().Count == 5 && service.GetHistory()[0].Action == AppointmentHistoryAction.Rescheduled, "only confirmation adds history");
    }

    private static int ConflictingDraft()
    {
        var service = NewService();
        var reader = new AppointmentReceptionReader(service);
        var selection = Selection(Row(service, "LAB-02"), "due") with { Intent = AppointmentReceptionIntent.PrepareReschedule };
        var current = Resolve(reader, selection)!;
        var conflict = service.RescheduleReviewed(current, Draft(current, new(9, 0)));
        return Check(conflict.Error == AppointmentError.ConflictChair, "prepare does not bypass slot conflict")
            + Check(ReferenceEquals(Resolve(reader, selection), current) && service.GetHistory().Count == 4, "rejected confirmation leaves reception snapshot current");
    }

    private static int AmbiguousReader()
    {
        var service = NewService();
        var row = Row(service, "LAB-02");
        var selection = Selection(row, "due");
        var summary = new AppointmentReceptionSummary(Day, ReviewTime, [row, row with { }], [], []);
        return Check(Resolve(new FixedReader(summary), selection) is null, "ambiguous duplicate row denied")
            + Check(Resolve(new FixedReader(summary with { ScheduledDue = [row], ReviewTime = new(10, 0) }), selection) is null, "mismatching reader review time denied");
    }

    private static AppointmentService NewService() => new(new InMemoryAppointmentRepository());
    private static Appointment Row(AppointmentService service, string id) => service.GetDay(Day).Single(row => row.Id == id);
    private static AppointmentReceptionSelection Selection(Appointment row, string queue) => new(Day, ReviewTime, queue, row, AppointmentReceptionIntent.OpenAgenda);
    private static Appointment? Resolve(IAppointmentReceptionReader reader, AppointmentReceptionSelection? selection) => AppointmentReceptionSelector.Resolve(reader, Day, selection);
    private static AppointmentDraft Draft(Appointment row, TimeOnly start) => new(row.Day, start, row.DurationMinutes, row.PatientId, row.TreatmentId, row.Chair);
    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V12 check failed: {label}");

    private sealed class FixedReader(AppointmentReceptionSummary summary) : IAppointmentReceptionReader
    {
        public AppointmentReceptionSummary Read(DateOnly day, TimeOnly reviewTime) => summary;
    }
}
