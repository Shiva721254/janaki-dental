namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public enum MobileSection { Schedule, Patients, Catalogue }
public enum MobileAccess { All, ScheduleOnly, DirectoryCatalogue, None }
public enum MobileMode { Ready, Loading, Unavailable, Locked, Denied }
public enum AppointmentStatus { All, Booked, Cancelled }
public enum PatientStatus { All, Active, Inactive }

public sealed record MobilePatient(string Id, string Name, PatientStatus Status);
public sealed record MobileTreatment(string Name, int Duration, decimal DemoFee);
public sealed record MobileAppointment(DateOnly Day, TimeOnly Start, int Chair,
    MobilePatient Patient, MobileTreatment Treatment, AppointmentStatus Status)
{
    public TimeOnly End => Start.AddMinutes(Treatment.Duration);
}

public interface IMobileReadModel
{
    IReadOnlyList<MobileAppointment> Agenda(DateOnly day, AppointmentStatus status);
    IReadOnlyList<MobilePatient> FindPatients(string query, PatientStatus status);
    IReadOnlyList<MobileTreatment> FindTreatments(string query);
}
