using System;
using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public interface IAppointmentService
{
    IReadOnlyList<Appointment> GetDay(DateOnly day);
    AppointmentResult Schedule(string? id, AppointmentDraft? draft);
    AppointmentResult Reschedule(string? id, AppointmentDraft? draft);
    AppointmentResult ChangeStatus(string? id, AppointmentStatus status);
}