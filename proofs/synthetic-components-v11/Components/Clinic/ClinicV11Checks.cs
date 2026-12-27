using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public static class ClinicV11Checks
{
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;

    public static int Run() => Filters() + ReviewSelection() + Scope() + StaleSelection() + DuplicateIds() + ReadOnly();

    private static SyntheticPatientService WithAgenda(AppointmentService shared)
        => new(new InMemorySyntheticPatientRepository(), new SharedSyntheticClinicAppointmentReader(shared));

    private static AppointmentService Fresh() => new(new InMemoryAppointmentRepository());

    private static int Filters()
    {
        var shared = Fresh();
        var service = WithAgenda(shared);
        var state = new SyntheticClinicAppointmentReviewState();
        return Expect(Seed(shared), "Fictional visits seeded")
            + Expect(VisibleIds(state, service).SequenceEqual(["LAB-01", "LAB-91", "LAB-92", "LAB-93"]), "All statuses in calendar order")
            + Filter(state, service, ClinicAppointmentFilter.Scheduled, "LAB-92")
            + Filter(state, service, ClinicAppointmentFilter.CheckedIn, "LAB-91")
            + Filter(state, service, ClinicAppointmentFilter.Completed, "LAB-01")
            + Filter(state, service, ClinicAppointmentFilter.Cancelled, "LAB-93")
            + Filter(state, service, (ClinicAppointmentFilter)999);
    }

    private static bool Seed(AppointmentService shared)
        => shared.Schedule("LAB-91", Draft(new(14, 0))).IsSuccess
            && shared.ChangeStatus("LAB-91", AppointmentStatus.CheckedIn).IsSuccess
            && shared.Schedule("LAB-92", Draft(new(15, 0))).IsSuccess
            && shared.Schedule("LAB-93", Draft(new(16, 0))).IsSuccess
            && shared.ChangeStatus("LAB-93", AppointmentStatus.Cancelled).IsSuccess;

    private static AppointmentDraft Draft(TimeOnly start)
        => new(AppointmentFixture.DemoDay, start, 30, "JD-1001", "T01", 1);

    private static int Filter(SyntheticClinicAppointmentReviewState state, ISyntheticPatientService service,
        ClinicAppointmentFilter filter, params string[] expected)
    {
        state.ChangeFilter(filter);
        return Expect(VisibleIds(state, service).SequenceEqual(expected), $"Exact filter {filter}")
            + Expect(state.Selected is null, "Filter clears previous review");
    }

    private static IEnumerable<string> VisibleIds(SyntheticClinicAppointmentReviewState state, ISyntheticPatientService service)
        => state.Visible(service, Dentist, "JD-1001").Select(entry => entry.AppointmentId);

    private static int ReviewSelection()
    {
        var shared = Fresh();
        var service = WithAgenda(shared);
        var state = new SyntheticClinicAppointmentReviewState();
        return Expect(Seed(shared), "Selection seed")
            + Expect(!state.Open(service, Dentist, "JD-1001", "LAB-92"), "Scheduled not reviewable")
            + Expect(!state.Open(service, Dentist, "JD-1001", "LAB-93"), "Cancelled not reviewable")
            + Expect(state.Open(service, Dentist, "JD-1001", "LAB-01"), "Completed opens")
            + Expect(state.Current(service, Dentist, "JD-1001")?.AppointmentId == "LAB-01", "Exact selected visit")
            + SelectionFilterChange(state, service);
    }

    private static int SelectionFilterChange(SyntheticClinicAppointmentReviewState state, ISyntheticPatientService service)
    {
        state.ChangeFilter(ClinicAppointmentFilter.CheckedIn);
        return Expect(state.Current(service, Dentist, "JD-1001") is null, "Changing filter closes template context")
            + Expect(!state.Open(service, Dentist, "JD-1001", "LAB-01"), "Outside-filter review denied")
            + Expect(state.Open(service, Dentist, "JD-1001", "LAB-91"), "Matching checked-in review allowed")
            + Reset(state, service);
    }

    private static int Reset(SyntheticClinicAppointmentReviewState state, ISyntheticPatientService service)
    {
        state.Reset();
        return Expect(state.Filter == ClinicAppointmentFilter.All && state.Selected is null, "New profile restores default filter")
            + Expect(VisibleIds(state, service).Count() == 4, "All status results restored");
    }

    private static int Scope()
    {
        var service = WithAgenda(Fresh());
        var state = new SyntheticClinicAppointmentReviewState();
        return Expect(state.Visible(service, ClinicDemoRole.Receptionist, "JD-1001").Count == 0, "Reception denied")
            + Expect(state.Visible(service, ClinicDemoRole.Unknown, "JD-1001").Count == 0, "Unknown role denied")
            + Expect(state.Visible(service, Dentist, "JD-1002").Count == 0, "Unassigned profile denied")
            + Expect(!state.Open(service, Dentist, "JD-1001", "LAB-03"), "Another patient review denied")
            + Expect(state.Open(service, Dentist, "JD-1001", "LAB-01"), "Assigned fixture opens")
            + Expect(state.Current(service, ClinicDemoRole.Receptionist, "JD-1001") is null && state.Selected is null, "Role change clears selection");
    }

    private static int StaleSelection()
    {
        var shared = Fresh();
        var service = WithAgenda(shared);
        var state = new SyntheticClinicAppointmentReviewState();
        return Expect(state.Open(service, Dentist, "JD-1003", "LAB-03"), "Checked-in fixture opens")
            + Expect(shared.ChangeStatus("LAB-03", AppointmentStatus.Completed).IsSuccess, "Fixture status transition")
            + Expect(state.Current(service, Dentist, "JD-1003") is null && state.Selected is null, "Old visit snapshot cleared")
            + Expect(state.Open(service, Dentist, "JD-1003", "LAB-03"), "Explicit fresh review")
            + Expect(state.Current(service, Dentist, "JD-1003")?.Status == SyntheticClinicAppointmentStatus.Completed, "Fresh snapshot has new status");
    }

    private static int DuplicateIds()
    {
        var service = new SyntheticPatientService(new InMemorySyntheticPatientRepository(), new DuplicateReader());
        var state = new SyntheticClinicAppointmentReviewState();
        return Expect(state.Visible(service, Dentist, "JD-1001").Count == 0, "Ambiguous appointment rows hidden")
            + Expect(!state.Open(service, Dentist, "JD-1001", "LAB-01"), "Ambiguous appointment identity denied")
            + Expect(state.Selected is null, "No ambiguous review retained");
    }

    private static int ReadOnly()
    {
        var shared = Fresh();
        var service = WithAgenda(shared);
        var history = shared.GetHistory().ToArray();
        var state = new SyntheticClinicAppointmentReviewState();
        state.ChangeFilter(ClinicAppointmentFilter.Completed);
        return Expect(VisibleIds(state, service).SequenceEqual(["LAB-01"]), "Completed read-only projection")
            + Expect(state.Open(service, Dentist, "JD-1001", "LAB-01"), "Read-only review")
            + Expect(state.Current(service, Dentist, "JD-1001") is not null, "Read-only snapshot remains current")
            + Expect(history.SequenceEqual(shared.GetHistory()), "Visibility and review never mutate agenda");
    }

    private static int Expect(bool condition, string description)
        => condition ? 1 : throw new InvalidOperationException($"Clinic V11 synthetic check failed: {description}");

    private sealed class DuplicateReader : ISyntheticClinicAppointmentReader
    {
        public IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber)
            => [new("LAB-01", clinicNumber, AppointmentFixture.DemoDay, new(9, 0), SyntheticClinicAppointmentStatus.Completed),
                new("LAB-01", clinicNumber, AppointmentFixture.DemoDay, new(10, 0), SyntheticClinicAppointmentStatus.CheckedIn)];
    }
}
