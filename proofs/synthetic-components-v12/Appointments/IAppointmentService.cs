using System;
using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public interface IAppointmentAgendaReader
{
    IReadOnlyList<Appointment> GetDay(DateOnly day);
}

public interface IAppointmentService : IAppointmentAgendaReader
{
    IReadOnlyList<AppointmentHistoryEntry> GetHistory();
    IReadOnlyList<ChairAvailability> GetChairAvailability(DateOnly day, TimeOnly start, int duration);
    AppointmentResult Cancel(Appointment? expected);
    AppointmentResult Schedule(string? id, AppointmentDraft? draft);
    AppointmentResult ScheduleNext(AppointmentDraft? draft);
    AppointmentResult Reschedule(string? id, AppointmentDraft? draft);
    AppointmentResult RescheduleReviewed(Appointment expected, AppointmentDraft? draft);
    AppointmentResult ChangeStatus(string? id, AppointmentStatus status);
    AppointmentResult ChangeStatusReviewed(Appointment? expected, AppointmentStatus status);
    void Reset();
}
