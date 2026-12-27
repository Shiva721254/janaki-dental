using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

internal static class BillingV10Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    private static Appointment First => AppointmentFixture.CreateSeed()[0];
    private static Appointment Second => AppointmentFixture.CreateSeed()[1] with { Status = AppointmentStatus.Completed };
    public static int Run() => SeedSummary() + ConfirmedSummary() + StaleSummary() + DayIsolation() + ResetSummary()
        + CatalogueChanges() + ReadOnlySummary() + InvalidCandidates();

    private static int SeedSummary()
    {
        var reader = new FixtureReader(AppointmentFixture.CreateSeed());
        var service = NewService(reader);
        var summary = service.GetDailySummary(Day)!;
        return Check(summary.Day == Day && summary.EligibleCount == 1 && summary.Eligible.Single().AppointmentId == "LAB-01", "only seed completed eligible")
            + Check(summary.PreparedCount == 0 && summary.ReconciledCount == 0 && summary.StaleCount == 0, "seed preparation counts empty")
            + Check(summary.EligibleTotal == 500m && summary.PreparedTotal == 0 && summary.ReconciledTotal == 0 && summary.StaleTotal == 0, "seed amounts exact")
            + Check(reader.Reads == 1, "single selected day candidate snapshot");
    }

    private static int ConfirmedSummary()
    {
        var service = NewService(new FixtureReader([First, Second]));
        service.BeginPreview(Day, Second.Id);
        var pending = service.GetDailySummary(Day)!;
        var count = Check(pending.EligibleCount == 2 && pending.EligibleTotal == 2000m && pending.PreparedCount == 0, "unconfirmed preview does not prepare");
        service.Confirm(service.Preview!.Token);
        var prepared = service.GetDailySummary(Day)!;
        return count + Check(prepared.EligibleCount == 1 && prepared.PreparedCount == 1 && prepared.NotReviewedCount == 1 && prepared.NotReviewedTotal == 1500m, "confirmed preparation only")
            + Check(prepared.PreparedTotal == 1500m && prepared.ReconciledCount == 0, "original illustrative amount") + ConfirmedReview(service, prepared);
    }

    private static int ConfirmedReview(AppointmentBillingPreparationService service, AppointmentBillingDailySummary prior)
    {
        service.BeginReconciliation(Day, Second.Id);
        var preview = service.GetDailySummary(Day)!;
        service.ConfirmReconciliation(service.ReconciliationPreview!.Token);
        var after = service.GetDailySummary(Day)!;
        return Check(preview.ReconciledCount == 0 && preview.NotReviewedCount == 1, "unconfirmed review does not reconcile")
            + Check(after.EligibleCount == 1 && after.PreparedCount == 1 && after.ReconciledCount == 1 && after.StaleCount == 0, "acknowledgement count exact")
            + Check(after.EligibleTotal == 500m && after.PreparedTotal == 1500m && after.ReconciledTotal == 1500m && after.NotReviewedTotal == 0m, "acknowledgement amounts exact")
            + Check(prior.NotReviewedCount == 1 && prior.ReconciledCount == 0 && after.Prepared.Single().State == AppointmentBillingReviewState.Reconciled, "prior snapshot remains unmodified");
    }

    private static int StaleSummary()
    {
        var reader = new FixtureReader([First, Second]);
        var service = NewService(reader);
        Acknowledge(service, Prepare(service, Second));
        reader.Rows = [First, Second with { Chair = 2 }];
        var summary = service.GetDailySummary(Day)!;
        return Check(summary.PreparedCount == 1 && summary.ReconciledCount == 0 && summary.StaleCount == 1 && summary.NotReviewedCount == 0, "stale previously acknowledged is excluded from reconciled")
            + Check(summary.PreparedTotal == 1500m && summary.StaleTotal == 1500m && summary.ReconciledTotal == 0m, "stale original amount preserved separately")
            + Check(summary.EligibleCount == 1 && summary.Eligible.Single().AppointmentId == First.Id, "stale identifier not eligible again");
    }

    private static int DayIsolation()
    {
        var moved = Second with { Day = Day.AddDays(1) };
        var reader = new FixtureReader([First, moved]);
        var service = NewService(reader);
        Prepare(service, moved);
        var day1 = service.GetDailySummary(Day)!;
        var day2 = service.GetDailySummary(Day.AddDays(1))!;
        return Check(day1.EligibleCount == 1 && day1.PreparedCount == 0 && day1.PreparedTotal == 0, "first day excludes second day")
            + Check(day2.EligibleCount == 0 && day2.PreparedCount == 1 && day2.PreparedTotal == 1500m, "second day exact") + EmptyAndInvalid(service, reader);
    }

    private static int EmptyAndInvalid(AppointmentBillingPreparationService service, FixtureReader reader)
    {
        var empty = service.GetDailySummary(Day.AddDays(2))!;
        var reads = reader.Reads;
        return Check(empty.EligibleCount == 0 && empty.PreparedCount == 0 && empty.ReconciledCount == 0 && empty.StaleCount == 0, "empty day counts")
            + Check(empty.EligibleTotal == 0 && empty.PreparedTotal == 0 && empty.ReconciledTotal == 0 && empty.StaleTotal == 0, "empty amounts")
            + Check(service.GetDailySummary(Day.AddDays(-1)) is null && service.GetDailySummary(Day.AddDays(3)) is null && reader.Reads == reads, "invalid days rejected before source read");
    }

    private static int ResetSummary()
    {
        var service = NewService(new FixtureReader([First]));
        Acknowledge(service, Prepare(service, First));
        var previous = service.GetDailySummary(Day)!;
        service.Reset();
        var reset = service.GetDailySummary(Day)!;
        return Check(reset.EligibleCount == 1 && reset.PreparedCount == 0 && reset.ReconciledCount == 0 && reset.PreparedTotal == 0, "reset excludes previous drafts")
            + Check(previous.ReconciledCount == 1 && previous.PreparedTotal == 500m, "previous summary immutable");
    }

    private static int CatalogueChanges()
    {
        var catalogue = new ChangingCatalogue();
        var service = new AppointmentBillingPreparationService(new FixtureReader([First]), catalogue, new InMemoryAppointmentBillingRepository());
        Acknowledge(service, Prepare(service, First));
        catalogue.Item = catalogue.Item with { UnitPrice = 800m };
        var changed = service.GetDailySummary(Day)!;
        return Check(changed.StaleCount == 1 && changed.StaleTotal == 500m && changed.PreparedTotal == 500m, "original amount not recatalogued")
            + Check(changed.ReconciledCount == 0 && changed.ReconciledTotal == 0, "catalogue change invalidates acknowledgement");
    }

    private static int ReadOnlySummary()
    {
        var agenda = new AppointmentService(new InMemoryAppointmentRepository());
        var service = NewService(agenda);
        var generic = new BillingDraftService(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());
        generic.Add("T02", 3);
        service.BeginPreview(Day, First.Id);
        var preview = service.Preview;
        var history = agenda.GetHistory().ToArray();
        var summary = service.GetDailySummary(Day)!;
        return Check(service.Preview == preview && service.Prepared(Day).Count == 0, "reading retains pending preview and no prepared writes")
            + Check(summary.PreparedTotal == 0 && generic.View().Total == 4500m && summary.EligibleTotal == 500m, "generic draft isolated") + CheckReadOnlyReview(service, agenda, history);
    }

    private static int CheckReadOnlyReview(AppointmentBillingPreparationService service, AppointmentService agenda, IReadOnlyList<AppointmentHistoryEntry> history)
    {
        service.Confirm(service.Preview!.Token);
        service.BeginReconciliation(Day, First.Id);
        var preview = service.ReconciliationPreview;
        var summary = service.GetDailySummary(Day)!;
        return Check(service.ReconciliationPreview == preview && summary.NotReviewedCount == 1 && summary.ReconciledCount == 0, "reading retains pending review")
            + Check(agenda.GetHistory().SequenceEqual(history) && agenda.GetDay(Day).SequenceEqual(AppointmentFixture.CreateSeed()), "no appointment writes");
    }

    private static int InvalidCandidates()
    {
        var reader = new FixtureReader([First, First, Second with { Status = AppointmentStatus.Cancelled }, Second with { Day = Day.AddDays(1) }]);
        var service = NewService(reader);
        var summary = service.GetDailySummary(Day)!;
        return Check(summary.EligibleCount == 0 && summary.EligibleTotal == 0, "duplicate, wrong day and cancelled rejected")
            + Check(summary.PreparedCount == 0, "invalid rows not prepared by projection");
    }

    private static AppointmentBillingDraft Prepare(AppointmentBillingPreparationService service, Appointment appointment)
    {
        if (service.BeginPreview(appointment.Day, appointment.Id) != AppointmentBillingIssue.None || service.Confirm(service.Preview!.Token) != AppointmentBillingIssue.None)
            throw new InvalidOperationException("Unable to prepare V10 fixture");
        return service.Prepared(appointment.Day).Single();
    }

    private static void Acknowledge(AppointmentBillingPreparationService service, AppointmentBillingDraft draft)
    {
        if (service.BeginReconciliation(draft.Day, draft.AppointmentId) != AppointmentBillingIssue.None || service.ConfirmReconciliation(service.ReconciliationPreview!.Token) != AppointmentBillingIssue.None)
            throw new InvalidOperationException("Unable to acknowledge V10 fixture");
    }

    private static AppointmentBillingPreparationService NewService(IAppointmentAgendaReader agenda) =>
        new(agenda, new BillingFixtureCatalogue(), new InMemoryAppointmentBillingRepository());
    private static int Check(bool condition, string description) => condition ? 1 : throw new InvalidOperationException($"Billing V10 check failed: {description}");

    private sealed class FixtureReader(IReadOnlyList<Appointment> rows) : IAppointmentAgendaReader
    {
        public IReadOnlyList<Appointment> Rows { get; set; } = rows;
        public int Reads { get; private set; }
        public IReadOnlyList<Appointment> GetDay(DateOnly day)
        {
            Reads++;
            return Rows;
        }
    }

    private sealed class ChangingCatalogue : IBillingCatalogue
    {
        public BillingCatalogueItem Item { get; set; } = new("T01", "Consultation", 500m);
        public IReadOnlyList<BillingCatalogueItem> Items => [Item];
        public BillingCatalogueItem? Find(string? code) => code == Item.Code ? Item : null;
    }
}
