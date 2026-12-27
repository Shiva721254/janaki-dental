using System;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentV8Checks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;
    private static AppointmentDraft Draft => new(Day, new(11, 0), 30, "JD-1001", "T01", 1);
    private static WaitingListEntry Candidate => new(Day, "JD-1001", "T01");

    public static int Run() => ReviewOnly() + TamperedSelection() + ConflictRetention() + ConfirmAndRemove()
        + StaleSelection() + SharedAgendaReset() + IdentifierContinuity();

    private static int ReviewOnly()
    {
        var scenario = new Scenario();
        var editor = new AppointmentEditorState();
        var prior = scenario.Service.GetDay(Day);
        editor.BeginWaitingCandidate(Candidate);
        return Check(editor.CreateDraft() == Draft, "editor populated with candidate identity")
            + Check(editor.Original is null && editor.Preview is null, "candidate not reschedule")
            + Check(scenario.Service.GetDay(Day).SequenceEqual(prior), "review no appointment mutation")
            + Check(scenario.Waiting.GetDay(Day).Single() == Candidate, "review retains queue")
            + Check(scenario.Service.GetHistory().Count == 4, "review no history mutation");
    }

    private static int TamperedSelection()
    {
        var scenario = new Scenario();
        var drafts = new[] { null, Draft with { PatientId = "JD-1002" }, Draft with { TreatmentId = "T02" },
            Draft with { Day = Day.AddDays(1) }, Draft with { DurationMinutes = 45 } };
        return drafts.Sum(draft => Check(scenario.Booking.Confirm(scenario.Reviewed, draft).Error == AppointmentError.InvalidFixture, "candidate identity and duration locked"))
            + Check(scenario.Waiting.GetDay(Day).Single() == Candidate, "tampered requests retain candidate")
            + Check(scenario.Service.GetHistory().Count == 4, "tamper no history mutation")
            + Check(scenario.Service.GetDay(Day).Count == 4, "tamper no agenda mutation");
    }

    private static int ConflictRetention()
    {
        var scenario = new Scenario();
        var prior = scenario.Service.GetDay(Day);
        return Check(scenario.Booking.Confirm(scenario.Reviewed, Draft with { Start = new(9, 45) }).Error == AppointmentError.ConflictChair, "chair conflict")
            + Check(scenario.Booking.Confirm(scenario.Reviewed, Draft with { Start = new(9, 0), Chair = 2 }).Error == AppointmentError.ConflictPatient, "patient conflict")
            + Check(scenario.Booking.Confirm(scenario.Reviewed, Draft with { Start = new(16, 45) }).Error == AppointmentError.InvalidTime, "closing boundary")
            + Check(scenario.Waiting.GetDay(Day).Single() == Candidate, "failed booking retains candidate")
            + Check(scenario.Service.GetDay(Day).SequenceEqual(prior), "conflicts no agenda mutation")
            + Check(scenario.Service.GetHistory().Count == 4, "conflicts no history mutation");
    }

    private static int ConfirmAndRemove()
    {
        var scenario = new Scenario();
        var before = AddOtherCandidates(scenario);
        var result = scenario.Booking.Confirm(scenario.Reviewed, Draft);
        return before + Check(result.IsSuccess && result.Value?.Id == "LAB-05", "explicit confirmation books next ID")
            + Check(scenario.Waiting.GetDay(Day).Single().PatientId == "JD-1002", "only chosen row removed")
            + Check(scenario.Waiting.GetDay(Day.AddDays(1)).Single().PatientId == Candidate.PatientId, "other day retained")
            + Check(scenario.Service.GetDay(Day).Count == 5 && scenario.Service.GetHistory()[0].Action == AppointmentHistoryAction.Booked, "one booking event")
            + Check(scenario.Booking.Confirm(scenario.Reviewed, Draft).Error == AppointmentError.StaleWrite, "repeat denied")
            + Check(scenario.Service.GetHistory().Count == 5, "repeat no extra event");
    }

    private static int AddOtherCandidates(Scenario scenario) =>
        Check(scenario.Waiting.Add(Day, "JD-1002", "T02") == WaitingListResult.Added, "another same-day request")
        + Check(scenario.Waiting.Add(Day.AddDays(1), "JD-1001", "T02") == WaitingListResult.Added, "other day request");

    private static int StaleSelection()
    {
        var scenario = new Scenario();
        return Check(scenario.Waiting.Remove(Day, Candidate.PatientId) == WaitingListResult.Removed, "remove candidate")
            + Check(scenario.Booking.Confirm(scenario.Reviewed, Draft).Error == AppointmentError.StaleWrite, "missing stale selection")
            + Check(scenario.Waiting.Add(Day, Candidate.PatientId, "T02") == WaitingListResult.Added, "replace request")
            + Check(scenario.Booking.Confirm(scenario.Reviewed, Draft).Error == AppointmentError.StaleWrite, "changed stale selection")
            + Check(scenario.Waiting.GetDay(Day).Single().TreatmentId == "T02", "replacement untouched")
            + Check(scenario.Service.GetHistory().Count == 4, "stale review no history event");
    }

    private static int SharedAgendaReset()
    {
        var scenario = new Scenario();
        var reader = AgendaReader(scenario.Service);
        var prior = reader.GetDay(Day);
        var result = scenario.Booking.Confirm(scenario.Reviewed, Draft);
        var after = reader.GetDay(Day);
        scenario.Service.Reset();
        return Check(result.IsSuccess && after.Count == 5, "same reader observed booking")
            + Check(reader.GetDay(Day).SequenceEqual(prior), "same reader observes reset seed")
            + Check(after.Count == 5 && scenario.Service.GetHistory().Count == 4, "snapshot detached; history reset");
    }

    private static int IdentifierContinuity()
    {
        var scenario = new Scenario();
        var shared = SharedService(scenario.Service);
        var first = shared.ScheduleNext(Draft);
        var cancelled = shared.Cancel(first.Value);
        var next = scenario.Service.ScheduleNext(Draft);
        return Check(first.Value?.Id == "LAB-05" && cancelled.IsSuccess, "first fictional ID cancelled")
            + Check(next.Value?.Id == "LAB-06", "cancelled ID not reused by same service")
            + Check(shared.GetDay(Day).Count == 6, "two distinct in-memory records")
            + Check(shared.GetHistory().Count == 7, "allocated IDs append exact events");
    }

    private static IAppointmentAgendaReader AgendaReader(IAppointmentAgendaReader reader) => reader;
    private static IAppointmentService SharedService(IAppointmentService service) => service;

    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V8 check failed: {label}");

    private sealed class Scenario
    {
        public AppointmentService Service { get; }
        public WaitingListService Waiting { get; }
        public WaitingListBookingService Booking { get; }
        public WaitingListEntry Reviewed { get; }

        public Scenario()
        {
            var patients = new SharedSyntheticAppointmentPatientDirectory(new InMemorySyntheticPatientRepository());
            Service = new(new InMemoryAppointmentRepository(), patients);
            Waiting = new(new InMemoryWaitingListRepository(), patients);
            Booking = new(Waiting, Service);
            if (Waiting.Add(Day, Candidate.PatientId, Candidate.TreatmentId) != WaitingListResult.Added)
                throw new InvalidOperationException("Could not seed fictional waiting review.");
            Reviewed = Waiting.GetDay(Day).Single();
        }
    }
}
