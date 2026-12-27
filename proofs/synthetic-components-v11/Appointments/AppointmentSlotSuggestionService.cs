using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public interface IAppointmentSlotSuggestionService
{
    IReadOnlyList<AppointmentDraft> ForWaiting(WaitingListEntry candidate, TimeOnly from);
    IReadOnlyList<AppointmentDraft> ForReschedule(Appointment expected, DateOnly day, TimeOnly from);
}

// Read-only single-session projection: an available result is not a reservation.
public sealed class AppointmentSlotSuggestionService(IAppointmentAgendaReader agenda,
    IAppointmentPatientDirectory patients, IWaitingListService waiting) : IAppointmentSlotSuggestionService
{
    private const int MaximumSuggestions = 6;

    public IReadOnlyList<AppointmentDraft> ForWaiting(WaitingListEntry candidate, TimeOnly from)
    {
        var treatment = AppointmentFixture.Treatments.SingleOrDefault(item => item.Id == candidate.TreatmentId);
        if (treatment is null || !WaitingCurrent(candidate) || !Active(candidate.PatientId))
            return Array.Empty<AppointmentDraft>();
        var draft = new AppointmentDraft(candidate.Day, from, treatment.DurationMinutes, candidate.PatientId, treatment.Id, 1);
        return Suggestions(draft, "");
    }

    public IReadOnlyList<AppointmentDraft> ForReschedule(Appointment expected, DateOnly day, TimeOnly from)
    {
        if (expected.Status != AppointmentStatus.Scheduled || !Current(expected))
            return Array.Empty<AppointmentDraft>();
        return Suggestions(new(day, from, expected.DurationMinutes, expected.PatientId, expected.TreatmentId, 1), expected.Id);
    }

    private bool WaitingCurrent(WaitingListEntry candidate) =>
        waiting.GetDay(candidate.Day).Any(item => ReferenceEquals(item, candidate));

    private bool Active(string id) => patients.Snapshot().Any(item => item.Id == id && item.Active);

    private bool Current(Appointment expected) =>
        agenda.GetDay(expected.Day).Any(item => ReferenceEquals(item, expected));

    private IReadOnlyList<AppointmentDraft> Suggestions(AppointmentDraft draft, string excludedId)
    {
        if (!AppointmentFixture.IsDemoDay(draft.Day) || AppointmentRules.Validate(draft, true) != AppointmentError.None)
            return Array.Empty<AppointmentDraft>();
        var rows = agenda.GetDay(draft.Day);
        var slots = CandidateSlots(draft).Where(slot => Free(slot, excludedId, rows)).Take(MaximumSuggestions).ToArray();
        return Array.AsReadOnly(slots);
    }

    private static IEnumerable<AppointmentDraft> CandidateSlots(AppointmentDraft draft) =>
        Enumerable.Range(0, 96).Select(i => draft.Start.AddMinutes(i * 5))
            .TakeWhile(start => start >= draft.Start && AppointmentRules.ValidSlot(start, draft.DurationMinutes))
            .SelectMany(start => new[] { draft with { Start = start, Chair = 1 }, draft with { Start = start, Chair = 2 } });

    private static bool Free(AppointmentDraft draft, string excludedId, IReadOnlyList<Appointment> rows) =>
        AppointmentRules.Conflict(new(excludedId, draft.Day, draft.Start, draft.DurationMinutes, draft.PatientId,
            draft.TreatmentId, draft.Chair, AppointmentStatus.Scheduled), rows) == AppointmentError.None;
}
