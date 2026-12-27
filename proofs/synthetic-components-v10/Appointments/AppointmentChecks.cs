using System;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public static class AppointmentChecks
{
    // Runner calls this once; every invocation creates fresh repositories and assertions.
    public static int Run()
    {
        var count = new AssertionCounter();
        FixtureAndBooking(count);
        InvalidDrafts(count);
        OperatingBoundaries(count);
        Conflicts(count);
        StatusLifecycle(count);
        Rescheduling(count);
        RepositoryBoundary(count);
        EditorWorkflow(count);
        return count.Total + AppointmentPlanningChecks.Run() + AppointmentV8Checks.Run() + AppointmentV9Checks.Run() + AppointmentV10Checks.Run();
    }

    private static void FixtureAndBooking(AssertionCounter count)
    {
        var scenario = new Scenario();
        count.Check(scenario.Service.GetDay(AppointmentFixture.DemoDay).Count == 4, "four seed appointments");
        count.Check(scenario.Service.GetDay(AppointmentFixture.DemoDay.AddDays(1)).Count == 0, "day filtering");
        count.Check(AppointmentFixture.Patients.Count == 4 && AppointmentFixture.Treatments.Count == 4, "shared fixtures");
        var result = scenario.Service.Schedule("LAB-05", Draft());
        count.Check(result.IsSuccess && result.Value?.Status == AppointmentStatus.Scheduled, "successful booking");
        count.Check(scenario.Service.GetDay(AppointmentFixture.DemoDay).Count == 5, "in-memory booking retained");
        count.Check(new Scenario().Repository.Snapshot().Count == 4, "fresh instance unaffected");
        FailSchedule(count, scenario, "LAB-05", Draft(), AppointmentError.DuplicateId);
    }

    private static void InvalidDrafts(AssertionCounter count)
    {
        var scenario = new Scenario();
        FailSchedule(count, scenario, null, Draft(), AppointmentError.InvalidId);
        FailSchedule(count, scenario, "REAL-01", Draft(), AppointmentError.InvalidId);
        FailSchedule(count, scenario, "LAB-05", null, AppointmentError.InvalidFixture);
        FailSchedule(count, scenario, "LAB-05", Draft() with { PatientId = "UNKNOWN" }, AppointmentError.InvalidFixture);
        FailSchedule(count, scenario, "LAB-05", Draft() with { TreatmentId = "UNKNOWN" }, AppointmentError.InvalidFixture);
        FailSchedule(count, scenario, "LAB-05", Draft() with { Chair = 3 }, AppointmentError.InvalidFixture);
        FailSchedule(count, scenario, "LAB-05", Draft() with { Day = new DateOnly(2100, 1, 1) }, AppointmentError.InvalidDate);
        foreach (var duration in new[] { -5, 0, 14, 17, 121, 125, int.MaxValue })
            FailSchedule(count, scenario, "LAB-05", Draft() with { DurationMinutes = duration }, AppointmentError.InvalidDuration);
    }

    private static void OperatingBoundaries(AssertionCounter count)
    {
        var scenario = new Scenario();
        foreach (var start in new[] { new TimeOnly(8, 55), new TimeOnly(9, 2), new TimeOnly(16, 50), new TimeOnly(17, 0), new TimeOnly(11, 0, 1) })
            FailSchedule(count, scenario, "LAB-05", Draft() with { Start = start }, AppointmentError.InvalidTime);
        var day = AppointmentFixture.DemoDay.AddDays(1);
        var shortest = Draft() with { Day = day, Start = new TimeOnly(9, 0), DurationMinutes = 15 };
        var longest = Draft() with { Day = day, Start = new TimeOnly(15, 0), DurationMinutes = 120 };
        count.Check(scenario.Service.Schedule("LAB-05", shortest).IsSuccess, "minimum duration at opening");
        count.Check(scenario.Service.Schedule("LAB-06", longest).Value?.End == new TimeOnly(17, 0), "maximum duration ends exactly at closing");
    }

    private static void Conflicts(AssertionCounter count)
    {
        var scenario = new Scenario();
        var chairConflict = Draft() with { PatientId = "JD-1004", Start = new TimeOnly(9, 50) };
        FailSchedule(count, scenario, "LAB-05", chairConflict, AppointmentError.ConflictChair);
        var patientConflict = Draft() with { Chair = 2, Start = new TimeOnly(9, 15) };
        FailSchedule(count, scenario, "LAB-05", patientConflict, AppointmentError.ConflictPatient);
        var adjacent = Draft() with { Start = new TimeOnly(9, 30), DurationMinutes = 15 };
        count.Check(scenario.Service.Schedule("LAB-05", adjacent).IsSuccess, "adjacent bookings allowed");
        var otherChair = Draft() with { Chair = 2, PatientId = "JD-1004", Start = new TimeOnly(9, 15) };
        count.Check(scenario.Service.Schedule("LAB-06", otherChair).IsSuccess, "distinct chair and patient allowed");
    }

    private static void StatusLifecycle(AssertionCounter count)
    {
        var scenario = new Scenario();
        Fail(count, scenario, () => scenario.Service.ChangeStatus("LAB-02", AppointmentStatus.Completed), AppointmentError.InvalidStatusTransition);
        count.Check(scenario.Service.ChangeStatus("LAB-02", AppointmentStatus.CheckedIn).IsSuccess, "scheduled to checked-in");
        count.Check(scenario.Service.ChangeStatus("LAB-02", AppointmentStatus.Completed).IsSuccess, "checked-in to completed");
        Fail(count, scenario, () => scenario.Service.ChangeStatus("LAB-02", AppointmentStatus.Cancelled), AppointmentError.InvalidStatusTransition);
        Fail(count, scenario, () => scenario.Service.ChangeStatus("LAB-04", (AppointmentStatus)999), AppointmentError.InvalidStatusTransition);
        count.Check(scenario.Service.ChangeStatus("LAB-04", AppointmentStatus.Cancelled).IsSuccess, "scheduled to cancelled");
        count.Check(scenario.Service.Schedule("LAB-05", Draft() with { PatientId = "JD-1004", TreatmentId = "T04", Start = new TimeOnly(13, 0), DurationMinutes = 20 }).IsSuccess, "cancelled slot released");
        Fail(count, scenario, () => scenario.Service.ChangeStatus("LAB-99", AppointmentStatus.Cancelled), AppointmentError.NotFound);
    }

    private static void Rescheduling(AssertionCounter count)
    {
        var scenario = new Scenario();
        var old = Draft() with { PatientId = "JD-1002", TreatmentId = "T02", Start = new TimeOnly(9, 45), DurationMinutes = 45 };
        count.Check(scenario.Service.Reschedule("LAB-02", old).IsSuccess, "reschedule excludes current slot");
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-02", old with { Start = new TimeOnly(9, 0) }), AppointmentError.ConflictChair);
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-01", Draft()), AppointmentError.InvalidStatusTransition);
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-99", Draft()), AppointmentError.NotFound);
        var success = scenario.Service.Reschedule("LAB-02", old with { Start = new TimeOnly(12, 0) });
        count.Check(success.IsSuccess && success.Value?.Id == "LAB-02" && success.Value?.Status == AppointmentStatus.Scheduled, "reschedule identity and status");
        count.Check(scenario.Service.GetDay(AppointmentFixture.DemoDay).Single(row => row.Id == "LAB-02").Start == new TimeOnly(12, 0), "changed slot visible");
    }

    private static void RepositoryBoundary(AssertionCounter count)
    {
        var scenario = new Scenario();
        var initial = scenario.Repository.Snapshot();
        var original = initial.Single(row => row.Id == "LAB-02");
        var changed = original with { Status = AppointmentStatus.CheckedIn };
        count.Check(scenario.Repository.TryReplace(original, changed), "compare-and-replace current row");
        count.Check(!scenario.Repository.TryReplace(original, original with { Status = AppointmentStatus.Cancelled }), "stale replacement rejected");
        count.Check(initial.Single(row => row.Id == "LAB-02") == original, "detached snapshot preserved");
        count.Check(scenario.Repository.Snapshot().Single(row => row.Id == "LAB-02") == changed, "stale attempt did not overwrite current");
        count.Check(!scenario.Repository.TryAdd(changed), "repository duplicate rejected");
    }

    private static void EditorWorkflow(AssertionCounter count)
    {
        InitialEditor(count);
        PreviewConflict(count);
        MoveAcrossDay(count);
        EditorPreservesIdentity(count);
        V6Workflow(count);
    }

    private static void V6Workflow(AssertionCounter count)
    {
        CancellationHistory(count);
        StaleCancellation(count);
        SharedDirectory(count);
        IdentityGuard(count);
        HistorySnapshots(count);
    }

    private static void CancellationHistory(AssertionCounter count)
    {
        var scenario = new Scenario();
        var original = scenario.Service.GetDay(AppointmentFixture.DemoDay).Single(row => row.Id == "LAB-04");
        count.Check(scenario.Service.GetHistory().Count == 4, "seed history");
        count.Check(scenario.Service.Cancel(original).IsSuccess, "cancel expected snapshot");
        var entry = scenario.Service.GetHistory()[0];
        count.Check(entry.Previous == original && entry.Current.Status == AppointmentStatus.Cancelled, "cancel history preserves before and after");
        count.Check(entry.Action == AppointmentHistoryAction.StatusChanged && entry.Sequence == 5, "cancel history sequencing");
        Fail(count, scenario, () => scenario.Service.Cancel(original), AppointmentError.StaleWrite);
        count.Check(scenario.Service.GetHistory().Count == 5, "stale cancellation produces no history");
    }

    private static void StaleCancellation(AssertionCounter count)
    {
        var scenario = new Scenario();
        var original = scenario.Service.GetDay(AppointmentFixture.DemoDay).Single(row => row.Id == "LAB-02");
        count.Check(scenario.Service.ChangeStatus(original.Id, AppointmentStatus.CheckedIn).IsSuccess, "state advances after preview");
        Fail(count, scenario, () => scenario.Service.Cancel(original), AppointmentError.StaleWrite);
        count.Check(scenario.Service.GetHistory().Count == 5, "stale preview cannot append event");
        var current = scenario.Service.GetDay(original.Day).Single(row => row.Id == original.Id);
        count.Check(scenario.Service.Cancel(current).IsSuccess, "fresh checked-in cancellation allowed");
        Fail(count, scenario, () => scenario.Service.Cancel(null), AppointmentError.InvalidId);
    }

    private static void SharedDirectory(AssertionCounter count)
    {
        var repository = new InMemorySyntheticPatientRepository();
        var directory = new SharedSyntheticAppointmentPatientDirectory(repository);
        var scenario = new Scenario(directory);
        var registered = repository.TryAdd(new SyntheticRegistrationDraft("Demo Patient E", "DEMO-1005"));
        count.Check(directory.Snapshot().Any(item => item.Id == registered!.ClinicNumber && item.Active), "confirmed synthetic patient available");
        count.Check(scenario.Service.Schedule("LAB-05", Draft() with { PatientId = registered!.ClinicNumber }).IsSuccess, "new active shared patient booked");
        FailSchedule(count, scenario, "LAB-06", Draft() with { PatientId = "JD-1004" }, AppointmentError.InvalidFixture);
        count.Check(directory.Snapshot().Any(item => item.Id == "JD-1004" && !item.Active), "inactive patient retained for history");
        count.Check(scenario.Service.Reschedule("LAB-04", Draft() with { PatientId = "JD-1004", TreatmentId = "T04", DurationMinutes = 20, Start = new TimeOnly(15, 0) }).IsSuccess, "existing inactive patient identity-preserving reschedule");
    }

    private static void IdentityGuard(AssertionCounter count)
    {
        var scenario = new Scenario();
        var draft = Draft() with { PatientId = "JD-1002", TreatmentId = "T02", DurationMinutes = 45 };
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-02", draft with { PatientId = "JD-1001" }), AppointmentError.InvalidFixture);
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-02", draft with { TreatmentId = "T01" }), AppointmentError.InvalidFixture);
        Fail(count, scenario, () => scenario.Service.Reschedule("LAB-02", draft with { DurationMinutes = 30 }), AppointmentError.InvalidFixture);
        count.Check(scenario.Service.GetHistory().Count == 4, "rejected identity edits do not affect history");
    }

    private static void HistorySnapshots(AssertionCounter count)
    {
        var scenario = new Scenario();
        var initial = scenario.Service.GetHistory();
        count.Check(scenario.Service.Schedule("LAB-05", Draft()).IsSuccess, "booking records history");
        count.Check(scenario.Service.Reschedule("LAB-05", Draft() with { Start = new TimeOnly(12, 0) }).IsSuccess, "rescheduling records history");
        var latest = scenario.Service.GetHistory();
        count.Check(latest[0].Action == AppointmentHistoryAction.Rescheduled && latest[1].Action == AppointmentHistoryAction.Booked, "history reverse chronological sequence");
        count.Check(latest[0].Previous?.Start == new TimeOnly(11, 0) && latest[0].Current.Start == new TimeOnly(12, 0), "history slot details preserved");
        count.Check(initial.Count == 4 && new Scenario().Service.GetHistory().Count == 4, "detached history; reset is seed-only");
    }

    private static void InitialEditor(AssertionCounter count)
    {
        var editor = new AppointmentEditorState();
        var rows = AppointmentFixture.CreateSeed();
        count.Check(editor.CreateDraft() == Draft(), "editor initial draft is fictional fixture");
        count.Check(!editor.TryPreview(), "preview requires scheduled row");
        count.Check(!editor.TryBegin(rows.Single(row => row.Id == "LAB-01")), "completed draft cannot start");
        count.Check(editor.TryBegin(rows.Single(row => row.Id == "LAB-02")), "scheduled draft can start");
        count.Check(editor.PatientId == "JD-1002" && editor.StartTime == "09:45", "editor initialized from original");
        count.Check(!editor.TryBegin(rows.Single(row => row.Id == "LAB-04")), "second draft cannot replace active draft");
        editor.Reset(AppointmentEditorState.DayText(AppointmentFixture.DemoDay));
        count.Check(editor.Original is null && editor.Preview is null && editor.CreateDraft() == Draft(), "discard restores defaults");
    }

    private static void PreviewConflict(AssertionCounter count)
    {
        var scenario = new Scenario();
        var editor = new AppointmentEditorState();
        var original = scenario.Repository.Snapshot().Single(row => row.Id == "LAB-02");
        count.Check(editor.TryBegin(original), "begin conflict test draft");
        editor.StartTime = "09:00";
        count.Check(editor.TryPreview(), "draft preview captures proposed values");
        editor.StartTime = "12:00";
        count.Check(editor.Preview?.Start == new TimeOnly(9, 0), "preview snapshot immutable");
        Fail(count, scenario, () => scenario.Service.Reschedule(original.Id, editor.Preview), AppointmentError.ConflictChair);
        count.Check(editor.Original == original && editor.Preview is not null, "rejected confirmation retains draft and original");
    }

    private static void MoveAcrossDay(AssertionCounter count)
    {
        var scenario = new Scenario();
        var editor = new AppointmentEditorState();
        var original = scenario.Repository.Snapshot().Single(row => row.Id == "LAB-02");
        count.Check(editor.TryBegin(original) && editor.TryPreview(), "begin across-day draft");
        editor.Reopen();
        count.Check(editor.Preview is null && editor.Original == original, "reopen preserves selected original");
        var nextDay = AppointmentFixture.DemoDay.AddDays(1);
        editor.Day = AppointmentEditorState.DayText(nextDay);
        count.Check(editor.TryPreview() && scenario.Service.Reschedule(original.Id, editor.Preview).IsSuccess, "confirm move to next demo day");
        count.Check(scenario.Service.GetDay(nextDay).Single().Id == original.Id && !scenario.Service.GetDay(original.Day).Any(row => row.Id == original.Id), "moved row visible only on destination day");
    }
    private static void EditorPreservesIdentity(AssertionCounter count)
    {
        var editor = new AppointmentEditorState();
        var original = AppointmentFixture.CreateSeed().Single(row => row.Id == "LAB-02");
        count.Check(editor.TryBegin(original), "begin identity preservation draft");
        editor.PatientId = "JD-1001";
        editor.TreatmentId = "T01";
        count.Check(editor.TryPreview() && editor.Preview?.PatientId == original.PatientId, "reschedule keeps original patient");
        count.Check(editor.Preview?.TreatmentId == original.TreatmentId && editor.Preview?.DurationMinutes == original.DurationMinutes, "reschedule keeps treatment and duration");
    }
    private static AppointmentDraft Draft() =>
        new(AppointmentFixture.DemoDay, new TimeOnly(11, 0), 30, "JD-1001", "T01", 1);

    private static void FailSchedule(AssertionCounter count, Scenario scenario, string? id, AppointmentDraft? draft, AppointmentError expected) =>
        Fail(count, scenario, () => scenario.Service.Schedule(id, draft), expected);

    private static void Fail(AssertionCounter count, Scenario scenario, Func<AppointmentResult> operation, AppointmentError expected)
    {
        var before = scenario.Repository.Snapshot();
        var result = operation();
        count.Check(!result.IsSuccess && result.Error == expected && result.Value is null, $"rejection: {expected}");
        count.Check(before.SequenceEqual(scenario.Repository.Snapshot()), $"no mutation: {expected}");
    }

    private sealed class Scenario
    {
        public InMemoryAppointmentRepository Repository { get; } = new();
        public AppointmentService Service { get; }

        public Scenario(IAppointmentPatientDirectory? directory = null) =>
            Service = new AppointmentService(Repository, directory);
    }

    private sealed class AssertionCounter
    {
        public int Total { get; private set; }

        public void Check(bool condition, string label)
        {
            if (!condition)
                throw new InvalidOperationException($"Synthetic appointment check failed: {label}");
            Total++;
        }
    }
}
