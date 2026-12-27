using System;
using System.Collections.Generic;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

internal static class ClinicAppointmentChecks
{
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;

    internal static int Run() => ReadChecks() + ScopeChecks() + InactiveAndMissingChecks()
        + SharedUpdateChecks() + ReadOnlyChecks();

    private static SyntheticPatientService WithAgenda(AppointmentService appointments)
        => new(new InMemorySyntheticPatientRepository(), new SharedSyntheticClinicAppointmentReader(appointments));

    private static int ReadChecks()
    {
        var clinic = WithAgenda(new AppointmentService(new InMemoryAppointmentRepository()));
        var expected = new SyntheticClinicAppointmentSummary("LAB-01", "JD-1001", AppointmentFixture.DemoDay,
            new TimeOnly(9, 0), SyntheticClinicAppointmentStatus.Completed);
        return Expect(clinic.GetAppointments(Dentist, " jd-1001 ").Single() == expected, "Assigned exact projected appointment")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-01") == expected, "Completed review")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1003", "LAB-03")?.Status == SyntheticClinicAppointmentStatus.CheckedIn, "Checked-in review")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-03") is null, "Other assigned patient's review denied")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-0") is null, "Partial appointment ID denied");
    }

    private static int ScopeChecks()
    {
        var reader = new CountingReader();
        var clinic = new SyntheticPatientService(new InMemorySyntheticPatientRepository(), reader);
        return Expect(clinic.GetAppointments(ClinicDemoRole.Receptionist, "JD-1001").Count == 0, "Reception summary denied")
            + Expect(clinic.GetAppointmentReview(ClinicDemoRole.Receptionist, "JD-1001", "LAB-01") is null, "Reception review denied")
            + Expect(clinic.GetAppointments(Dentist, "JD-1002").Count == 0, "Unassigned summary denied")
            + Expect(clinic.GetAppointments(ClinicDemoRole.Unknown, "JD-1001").Count == 0, "Unknown role denied")
            + Expect(clinic.GetAppointments(Dentist, "DEMO-1001").Count == 0, "Phone token denied")
            + Expect(reader.Reads == 0, "Denied scopes never query appointments")
            + Expect(clinic.GetAppointments(Dentist, "JD-1001").Count == 0 && reader.Reads == 1, "Mismatched reader projection filtered");
    }

    private static int InactiveAndMissingChecks()
    {
        var reader = new CountingReader();
        var inactive = new SyntheticPatientService(new InactiveFixture(), reader);
        var normal = new SyntheticPatientService(new InMemorySyntheticPatientRepository());
        return Expect(inactive.GetAppointments(Dentist, "JD-1004").Count == 0, "Inactive assigned summary denied")
            + Expect(inactive.GetAppointmentReview(Dentist, "JD-1004", "LAB-04") is null, "Inactive review denied")
            + Expect(reader.Reads == 0, "Inactive scope never queries appointments")
            + Expect(normal.GetAppointments(Dentist, "JD-1001").Count == 0, "No reader means no appointment data");
    }

    private static int SharedUpdateChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var clinic = WithAgenda(shared);
        var draft = new AppointmentDraft(AppointmentFixture.DemoDay.AddDays(1), new(10, 0), 30, "JD-1001", "T01", 1);
        return Expect(shared.Schedule("LAB-99", draft).IsSuccess, "Explicit fictional booking seed")
            + Expect(clinic.GetAppointments(Dentist, "JD-1001").Count == 2, "Same reader sees new demo day booking")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-99") is null, "Scheduled review denied")
            + Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.CheckedIn).IsSuccess, "Explicit check-in seed")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-99")?.Status == SyntheticClinicAppointmentStatus.CheckedIn, "Reader sees check-in")
            + CheckCancellation(shared, clinic);
    }

    private static int CheckCancellation(AppointmentService shared, SyntheticPatientService clinic)
        => Expect(shared.ChangeStatus("LAB-99", AppointmentStatus.Cancelled).IsSuccess, "Explicit cancellation seed")
            + Expect(clinic.GetAppointments(Dentist, "JD-1001").Any(item => item.AppointmentId == "LAB-99" && item.Status == SyntheticClinicAppointmentStatus.Cancelled), "Cancelled shown read-only")
            + Expect(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-99") is null, "Cancelled review denied");

    private static int ReadOnlyChecks()
    {
        var shared = new AppointmentService(new InMemoryAppointmentRepository());
        var clinic = WithAgenda(shared);
        var before = shared.GetHistory().ToArray();
        var actual = clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-01");
        return Expect(actual is not null, "Review can be displayed")
            + Expect(before.SequenceEqual(shared.GetHistory()), "Review reads do not modify appointment history")
            + Expect(shared.GetDay(AppointmentFixture.DemoDay)[0].Status == AppointmentStatus.Completed, "Review retains appointment status");
    }

    private static int Expect(bool condition, string description)
        => condition ? 1 : throw new InvalidOperationException($"Clinic V8 synthetic check failed: {description}");

    private sealed class CountingReader : ISyntheticClinicAppointmentReader
    {
        public int Reads { get; private set; }

        public IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber)
        {
            Reads++;
            return [new("LAB-03", "JD-1003", AppointmentFixture.DemoDay, new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn)];
        }
    }

    private sealed class InactiveFixture : ISyntheticPatientRepository
    {
        public IReadOnlyList<SyntheticPatient> Snapshot() => [new("JD-1004", "Demo Patient D", "DEMO-1004", false, true)];
        public SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft) => throw new NotSupportedException();
    }
}
