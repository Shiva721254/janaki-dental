using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

internal static class BillingV8Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;

    public static int Run() => CheckEligibility() + CheckCompletedFlow() + CheckPreviewLifecycle()
        + CheckStaleAppointment() + CheckDuplicateAcrossServices() + CheckInvalidSource() + CheckIndependentDraft() + CheckReset();

    private static int CheckEligibility()
    {
        var appointments = NewAppointments();
        var service = NewService(appointments);
        var seed = service.Eligible(Day).Single();
        return Check(seed.AppointmentId == "LAB-01" && seed.PatientId == "JD-1001", "exact completed seed") +
            Check(seed.Item.Code == "T01" && seed.Total == 500m, "fixture catalogue assignment") +
            Check(service.BeginPreview(Day, "LAB-02") == AppointmentBillingIssue.NotEligible, "scheduled excluded") +
            Check(service.BeginPreview(Day, "LAB-03") == AppointmentBillingIssue.NotEligible, "checked-in excluded") +
            Check(service.BeginPreview(Day, "lab-01") == AppointmentBillingIssue.NotEligible, "case-exact ID") +
            Check(service.Eligible(Day.AddDays(1)).Count == 0, "day scoped");
    }

    private static int CheckCompletedFlow()
    {
        var appointments = NewAppointments();
        var service = NewService(appointments);
        var count = Complete(appointments) + Check(appointments.ChangeStatus("LAB-04", AppointmentStatus.Cancelled).IsSuccess, "cancel fourth seed");
        var before = appointments.GetHistory().Count;
        var draft = service.Eligible(Day).Single(item => item.AppointmentId == "LAB-02");
        return count + Check(draft.PatientId == "JD-1002" && draft.Item.Code == "T02" && draft.Total == 1500m, "exact cleaning completed draft")
            + Check(service.Eligible(Day).Count == 2, "cancelled excluded")
            + PrepareAndVerify(service) + Check(appointments.GetHistory().Count == before, "billing does not mutate agenda");
    }

    private static int PrepareAndVerify(AppointmentBillingPreparationService service)
    {
        var count = Check(service.BeginPreview(Day, "LAB-02") == AppointmentBillingIssue.None, "preview opens");
        var preview = service.Preview!;
        return count + Check(service.Prepared(Day).Count == 0, "preview does not prepare")
            + Check(service.Confirm(preview.Token) == AppointmentBillingIssue.None, "explicit confirm")
            + Check(service.Prepared(Day).Single() == preview.Draft, "prepared exact snapshot")
            + Check(service.Eligible(Day).All(row => row.AppointmentId != "LAB-02"), "prepared removed from eligible")
            + Check(service.Confirm(preview.Token) == AppointmentBillingIssue.InvalidPreview, "token cannot replay")
            + Check(service.BeginPreview(Day, "LAB-02") == AppointmentBillingIssue.Duplicate, "duplicate exact ID blocked");
    }

    private static int CheckPreviewLifecycle()
    {
        var service = NewService(NewAppointments());
        service.BeginPreview(Day, "LAB-01");
        var first = service.Preview!;
        service.BeginPreview(Day, "LAB-01");
        var second = service.Preview!;
        return Check(first.Token != second.Token, "preview tokens unique") +
            Check(service.Confirm(first.Token) == AppointmentBillingIssue.InvalidPreview && service.Preview == second, "old token rejected") +
            Check(service.Discard(second.Token) == AppointmentBillingIssue.None && service.Preview is null, "discard clears preview") +
            Check(service.Confirm(second.Token) == AppointmentBillingIssue.InvalidPreview && service.Prepared(Day).Count == 0, "discard cannot prepare");
    }

    private static int CheckStaleAppointment()
    {
        var appointments = NewAppointments();
        var service = NewService(appointments);
        var count = Complete(appointments);
        service.BeginPreview(Day, "LAB-02");
        var token = service.Preview!.Token;
        appointments.Reset();
        return count + Check(service.Confirm(token) == AppointmentBillingIssue.StaleAppointment, "reset invalidates changed completed state") +
            Check(service.Preview is null && service.Prepared(Day).Count == 0, "stale does not prepare");
    }

    private static int CheckDuplicateAcrossServices()
    {
        var appointments = NewAppointments();
        var repository = new InMemoryAppointmentBillingRepository();
        var first = NewService(appointments, repository);
        var second = NewService(appointments, repository);
        first.BeginPreview(Day, "LAB-01");
        second.BeginPreview(Day, "LAB-01");
        return Check(first.Confirm(first.Preview!.Token) == AppointmentBillingIssue.None, "first prep wins") +
            Check(second.Confirm(second.Preview!.Token) == AppointmentBillingIssue.Duplicate, "duplicate checked again on confirm") +
            Check(second.Prepared(Day).Count == 1, "single prepared snapshot");
    }

    private static int CheckInvalidSource()
    {
        var seed = AppointmentFixture.CreateSeed()[0];
        var reader = new TestAgendaReader([seed, seed with { PatientId = "JD-1002" }, seed with { Id = "LAB-09", TreatmentId = "unknown" },
            seed with { Id = "LAB-10", PatientId = "not-a-demo-id" }, seed with { Id = "LAB-11", Day = Day.AddDays(1) }]);
        var service = NewService(reader);
        return Check(service.Eligible(Day).Count == 0, "ambiguous, unknown, non-demo and wrong day excluded") +
            Check(service.BeginPreview(Day, seed.Id) == AppointmentBillingIssue.NotEligible, "ambiguous exact ID rejected") +
            Check(service.Eligible(Day.AddDays(-1)).Count == 0 && reader.Calls == 2, "out-of-demo day does not query reader");
    }

    private static int CheckIndependentDraft()
    {
        var generic = new BillingDraftService(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());
        var service = NewService(NewAppointments());
        generic.Add("T01", 2);
        service.BeginPreview(Day, "LAB-01");
        service.Confirm(service.Preview!.Token);
        generic.Reset();
        return Check(service.Prepared(Day).Single().Total == 500m && generic.View().Total == 0m, "separate V7 draft reset") +
            Check(NewService(NewAppointments()).Prepared(Day).Count == 0, "new lab session independent");
    }

    private static int CheckReset()
    {
        var service = NewService(NewAppointments());
        service.BeginPreview(Day, "LAB-01");
        service.Confirm(service.Preview!.Token);
        service.BeginPreview(Day, "LAB-01");
        service.Reset();
        return Check(service.Prepared(Day).Count == 0 && service.Preview is null, "reset clears saved preparations") + CheckResetTokens(service);
    }

    private static int CheckResetTokens(AppointmentBillingPreparationService service)
    {
        service.BeginPreview(Day, "LAB-01");
        var token = service.Preview!.Token;
        service.Reset();
        service.BeginPreview(Day, "LAB-01");
        return Check(service.Preview!.Token > token, "reset does not reuse tokens") +
            Check(service.Confirm(token) == AppointmentBillingIssue.InvalidPreview, "reset invalidates old token");
    }

    private static int Complete(AppointmentService appointments) =>
        Check(appointments.ChangeStatus("LAB-02", AppointmentStatus.CheckedIn).IsSuccess, "check in before completion") +
        Check(appointments.ChangeStatus("LAB-02", AppointmentStatus.Completed).IsSuccess, "complete before preparation");

    private static AppointmentService NewAppointments() => new(new InMemoryAppointmentRepository());

    private static AppointmentBillingPreparationService NewService(IAppointmentAgendaReader reader, IAppointmentBillingRepository? repository = null) =>
        new(reader, new BillingFixtureCatalogue(), repository ?? new InMemoryAppointmentBillingRepository());

    private static int Check(bool condition, string description) => condition ? 1 :
        throw new InvalidOperationException($"V8 billing proof failed: {description}");

    private sealed class TestAgendaReader(IReadOnlyList<Appointment> rows) : IAppointmentAgendaReader
    {
        public int Calls { get; private set; }

        public IReadOnlyList<Appointment> GetDay(DateOnly day)
        {
            Calls++;
            return rows;
        }
    }
}


