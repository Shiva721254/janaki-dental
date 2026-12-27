using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public interface IWaitingListBookingService
{
    AppointmentResult Confirm(WaitingListEntry candidate, AppointmentDraft? draft);
}

// Isolated single-threaded composition only; not a durable or distributed transaction.
public sealed class WaitingListBookingService(IWaitingListService waiting, IAppointmentService appointments) : IWaitingListBookingService
{
    public AppointmentResult Confirm(WaitingListEntry candidate, AppointmentDraft? draft)
    {
        if (!waiting.GetDay(candidate.Day).Any(item => ReferenceEquals(item, candidate)))
            return AppointmentResult.Failure(AppointmentError.StaleWrite);
        if (!MatchesCandidate(candidate, draft))
            return AppointmentResult.Failure(AppointmentError.InvalidFixture);
        var result = appointments.ScheduleNext(draft);
        if (result.IsSuccess)
            waiting.Remove(candidate.Day, candidate.PatientId);
        return result;
    }

    private static bool MatchesCandidate(WaitingListEntry candidate, AppointmentDraft? draft) =>
        draft is not null && candidate.Day == draft.Day && candidate.PatientId == draft.PatientId
        && candidate.TreatmentId == draft.TreatmentId && AppointmentFixture.Treatments.Any(item =>
            item.Id == candidate.TreatmentId && item.DurationMinutes == draft.DurationMinutes);
}
