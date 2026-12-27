using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentV9Checks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;
    private static AppointmentDraft WaitingDraft => new(Day, new(16, 0), 30, "JD-1001", "T01", 1);

    public static int Run() => WaitingSuggestions() + WaitingBounds() + InactiveCandidate() + ReplacedCandidate()
        + SuggestionConflict() + RescheduleSuggestions() + RescheduleDayAndStatus() + StaleReschedule();

    private static int WaitingSuggestions()
    {
        var scenario = new Scenario();
        var slots = scenario.Suggestions.ForWaiting(scenario.Candidate, new(9, 0));
        return Check(slots.Count == 6, "bounded suggestions")
            + Check(slots[0] == WaitingDraft with { Start = new(9, 30), Chair = 2 }, "skip both patient and chair conflicts")
            + Check(slots.All(slot => slot.Day == Day && slot.PatientId == "JD-1001" && slot.TreatmentId == "T01" && slot.DurationMinutes == 30), "exact request scope")
            + Check(slots.SequenceEqual(slots.OrderBy(slot => slot.Start).ThenBy(slot => slot.Chair)), "chronological and chair order")
            + Check(Unchanged(scenario), "read only suggestions");
    }

    private static int WaitingBounds()
    {
        var scenario = new Scenario();
        var closing = scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 30));
        return Check(closing.Count == 2 && closing.All(slot => slot.Start == new TimeOnly(16, 30)), "ends exactly at closing")
            + Check(scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 35)).Count == 0, "full duration fit required")
            + Check(scenario.Suggestions.ForWaiting(scenario.Candidate, new(8, 55)).Count == 0, "before opening denied")
            + Check(scenario.Suggestions.ForWaiting(scenario.Candidate, new(9, 1)).Count == 0, "off grid denied")
            + Check(scenario.Suggestions.ForWaiting(scenario.Candidate with { Day = Day.AddDays(1) }, new(9, 0)).Count == 0, "fabricated day scope denied")
            + Check(Unchanged(scenario), "invalid suggestion requests do not mutate");
    }

    private static int InactiveCandidate()
    {
        var scenario = new Scenario();
        var suggested = scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 0))[0];
        scenario.Directory.Active = false;
        return Check(scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 0)).Count == 0, "inactive candidate gets no slots")
            + Check(scenario.Booking.Confirm(scenario.Candidate, suggested).Error == AppointmentError.InvalidFixture, "inactive after review denied at confirmation")
            + Check(Unchanged(scenario), "inactive confirmation retains queue and agenda history");
    }

    private static int ReplacedCandidate()
    {
        var scenario = new Scenario();
        scenario.Waiting.Remove(Day, scenario.Candidate.PatientId);
        scenario.Waiting.Add(Day, scenario.Candidate.PatientId, scenario.Candidate.TreatmentId);
        var replacement = scenario.Waiting.GetDay(Day).Single();
        return Check(replacement == scenario.Candidate && !ReferenceEquals(replacement, scenario.Candidate), "same values but new queue entry")
            + Check(scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 0)).Count == 0, "stale review offers no slot")
            + Check(scenario.Booking.Confirm(scenario.Candidate, WaitingDraft).Error == AppointmentError.StaleWrite, "identical re-add stale confirmation denied")
            + Check(ReferenceEquals(scenario.Waiting.GetDay(Day).Single(), replacement), "fresh replacement retained")
            + Check(scenario.Service.GetDay(Day).Count == 4 && scenario.Service.GetHistory().Count == 4, "stale confirmation no appointment mutation");
    }

    private static int SuggestionConflict()
    {
        var scenario = new Scenario();
        var first = scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 0))[0];
        var occupied = scenario.Service.ScheduleNext(first with { PatientId = "JD-1002" });
        var result = scenario.Booking.Confirm(scenario.Candidate, first);
        return Check(occupied.IsSuccess && result.Error == AppointmentError.ConflictChair, "later occupation rejects suggested slot")
            + Check(!scenario.Suggestions.ForWaiting(scenario.Candidate, new(16, 0)).Contains(first), "refreshed suggestions exclude occupied chair")
            + Check(ReferenceEquals(scenario.Waiting.GetDay(Day).Single(), scenario.Candidate), "conflict retains selected candidate")
            + Check(scenario.Service.GetDay(Day).Count == 5 && scenario.Service.GetHistory().Count == 5, "only other booking appended event");
    }

    private static int RescheduleSuggestions()
    {
        var scenario = new Scenario();
        var original = scenario.Service.GetDay(Day).Single(row => row.Id == "LAB-02");
        var slots = scenario.Suggestions.ForReschedule(original, Day, original.Start);
        var proposal = slots[0];
        return Check(proposal.Start == original.Start && proposal.Chair == original.Chair, "own row excluded from conflict")
            + Check(slots.All(slot => slot.PatientId == original.PatientId && slot.TreatmentId == original.TreatmentId && slot.DurationMinutes == original.DurationMinutes), "reschedule exact identity")
            + Check(Unchanged(scenario), "reschedule options do not mutate queue or records")
            + Check(scenario.Service.RescheduleReviewed(original, proposal with { PatientId = "JD-1001" }).Error == AppointmentError.InvalidFixture, "confirmation preserves original identity")
            + Check(Unchanged(scenario), "tampered reschedule no mutation");
    }

    private static int RescheduleDayAndStatus()
    {
        var scenario = new Scenario();
        var original = scenario.Service.GetDay(Day).Single(row => row.Id == "LAB-02");
        var next = scenario.Suggestions.ForReschedule(original, Day.AddDays(1), new(9, 0));
        return Check(next.Count == 6 && next.All(slot => slot.Day == Day.AddDays(1)), "selected destination day")
            + Check(scenario.Suggestions.ForReschedule(original, Day.AddDays(3), new(9, 0)).Count == 0, "invalid destination day denied")
            + Check(scenario.Suggestions.ForReschedule(scenario.Service.GetDay(Day).Single(row => row.Id == "LAB-01"), Day, new(9, 0)).Count == 0, "completed row denied")
            + Check(scenario.Service.RescheduleReviewed(original, next[0]).IsSuccess, "explicit reviewed confirmation moves appointment")
            + Check(scenario.Service.GetDay(Day.AddDays(1)).Single().Id == original.Id && scenario.Service.GetHistory().Count == 5, "one moved record and event");
    }

    private static int StaleReschedule()
    {
        var scenario = new Scenario();
        var original = scenario.Service.GetDay(Day).Single(row => row.Id == "LAB-02");
        var slot = scenario.Suggestions.ForReschedule(original, Day, original.Start)[0];
        scenario.Service.Reschedule(original.Id, slot with { Start = new(12, 0) });
        scenario.Service.Reschedule(original.Id, slot);
        return Check(scenario.Suggestions.ForReschedule(original, Day, original.Start).Count == 0, "identical move back invalidates review")
            + Check(scenario.Service.RescheduleReviewed(original, slot with { Start = new(14, 0) }).Error == AppointmentError.StaleWrite, "stale reschedule denied")
            + Check(scenario.Service.GetDay(Day).Single(row => row.Id == original.Id) == original && scenario.Service.GetHistory().Count == 6, "stale move no event");
    }

    private static bool Unchanged(Scenario scenario) => scenario.Service.GetDay(Day).SequenceEqual(AppointmentFixture.CreateSeed())
        && scenario.Service.GetHistory().Count == 4 && ReferenceEquals(scenario.Waiting.GetDay(Day).Single(), scenario.Candidate);

    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V9 check failed: {label}");

    private sealed class Scenario
    {
        public MutablePatientDirectory Directory { get; } = new();
        public AppointmentService Service { get; }
        public WaitingListService Waiting { get; }
        public WaitingListBookingService Booking { get; }
        public AppointmentSlotSuggestionService Suggestions { get; }
        public WaitingListEntry Candidate { get; }

        public Scenario()
        {
            Service = new(new InMemoryAppointmentRepository(), Directory);
            Waiting = new(new InMemoryWaitingListRepository(), Directory);
            Booking = new(Waiting, Service);
            Suggestions = new(Service, Directory, Waiting);
            if (Waiting.Add(Day, WaitingDraft.PatientId, WaitingDraft.TreatmentId) != WaitingListResult.Added)
                throw new InvalidOperationException("Could not seed fictional waiting review.");
            Candidate = Waiting.GetDay(Day).Single();
        }
    }

    private sealed class MutablePatientDirectory : IAppointmentPatientDirectory
    {
        public bool Active { get; set; } = true;
        public IReadOnlyList<AppointmentPatient> Snapshot() => AppointmentFixture.Patients.Select(item =>
            new AppointmentPatient(item.Id, item.Name, item.Id != "JD-1001" || Active)).ToArray();
    }
}
