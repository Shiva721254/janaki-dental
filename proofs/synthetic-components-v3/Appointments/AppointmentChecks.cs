using System;
using System.Linq;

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
        return count.Total;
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
        public IAppointmentService Service { get; }

        public Scenario() => Service = new AppointmentService(Repository);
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