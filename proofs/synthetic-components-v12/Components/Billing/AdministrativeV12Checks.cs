using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public static class AdministrativeV12Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    public static int Run() => SeedAndIsolation() + ConnectedLifecycle() + ReconciliationAndReset() + InvalidScope();

    private static int SeedAndIsolation()
    {
        var session = new Session();
        var report = session.Reader.GetDay(Day)!;
        var empty = session.Reader.GetDay(Day.AddDays(1))!;
        return Check(report.Day == Day && report.AppointmentTotal == 4, "exact day and total")
            + Check(report.Agenda.Scheduled == 2 && report.Agenda.CheckedIn == 1 && report.Agenda.Completed == 1 && report.Agenda.Cancelled == 0, "seed agenda values")
            + Check(report.BillingAttention == 1 && report.Billing.EligibleCount == 1, "seed billing work")
            + Check(empty.AppointmentTotal == 0 && empty.BillingAttention == 0, "day isolation")
            + Check(session.Agenda.GetHistory().Count == 4 && session.Billing.Preview is null, "read-only review");
    }

    private static int ConnectedLifecycle()
    {
        var session = new Session();
        var original = session.Reader.GetDay(Day)!;
        var checkedIn = session.Agenda.ChangeStatus("LAB-02", AppointmentStatus.CheckedIn);
        var completed = session.Agenda.ChangeStatus("LAB-02", AppointmentStatus.Completed);
        var report = session.Reader.GetDay(Day)!;
        return Check(checkedIn.IsSuccess && completed.IsSuccess, "fictional lifecycle")
            + Check(report.Agenda.Completed == 2 && report.Agenda.Scheduled == 1 && report.BillingAttention == 2, "connected completion")
            + Check(original.Agenda.Completed == 1 && original.BillingAttention == 1, "earlier snapshot unchanged")
            + Check(session.Agenda.GetHistory().Count == 6 && session.Billing.Prepared(Day).Count == 0, "review never prepares");
    }

    private static int ReconciliationAndReset()
    {
        var session = new Session();
        Prepare(session.Billing);
        var prepared = session.Reader.GetDay(Day)!;
        Reconcile(session.Billing);
        var reconciled = session.Reader.GetDay(Day)!;
        session.Agenda.Reset();
        session.Billing.Reset();
        return Check(prepared.Billing.NotReviewedCount == 1 && prepared.BillingAttention == 1, "preparation requires review")
            + Check(reconciled.Billing.ReconciledCount == 1 && reconciled.BillingAttention == 0, "reconciled excluded")
            + Check(session.Reader.GetDay(Day)!.BillingAttention == 1, "reset restores seed");
    }

    private static int InvalidScope()
    {
        var session = new Session();
        var reader = new AdministrativeDailyReader(new AppointmentDayUtilizationReader(session.Agenda), new WrongDayReader());
        return Check(session.Reader.GetDay(Day.AddDays(-1)) is null, "outside fixture rejected")
            + Check(reader.GetDay(Day) is null, "mismatched billing day rejected");
    }

    private static void Prepare(AppointmentBillingPreparationService service)
    {
        if (service.BeginPreview(Day, "LAB-01") != AppointmentBillingIssue.None || service.Confirm(service.Preview!.Token) != AppointmentBillingIssue.None)
            throw new InvalidOperationException("Unable to prepare fictional draft");
    }

    private static void Reconcile(AppointmentBillingPreparationService service)
    {
        if (service.BeginReconciliation(Day, "LAB-01") != AppointmentBillingIssue.None || service.ConfirmReconciliation(service.ReconciliationPreview!.Token) != AppointmentBillingIssue.None)
            throw new InvalidOperationException("Unable to reconcile fictional draft");
    }

    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Administration V12: {label}");

    private sealed class WrongDayReader : IAppointmentBillingDailyReader
    {
        public AppointmentBillingDailySummary GetDailySummary(DateOnly day) => new(day.AddDays(1), [], []);
    }

    private sealed class Session
    {
        public AppointmentService Agenda { get; } = new(new InMemoryAppointmentRepository());
        public AppointmentBillingPreparationService Billing { get; }
        public AdministrativeDailyReader Reader { get; }
        public Session()
        {
            Billing = new(Agenda, new BillingFixtureCatalogue(), new InMemoryAppointmentBillingRepository());
            Reader = new(new AppointmentDayUtilizationReader(Agenda), Billing);
        }
    }
}

