using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

internal static class BillingV9Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    private static Appointment Seed => AppointmentFixture.CreateSeed()[0];

    public static int Run() => CheckReviewLifecycle() + CheckStaleBeforeReview() + CheckDriftAfterPreview()
        + CheckStaleAfterAcknowledgement() + CheckDuplicateAcknowledgement() + CheckReset()
        + CheckCrossPreview() + CheckCatalogueDrift() + CheckNoAppointmentWrites();

    private static int CheckReviewLifecycle()
    {
        var service = NewService(new FixtureReader([Seed]));
        var draft = Prepare(service);
        var count = Check(service.ReviewState(draft) == AppointmentBillingReviewState.NotReviewed, "prepared draft starts unreviewed");
        var first = Preview(service);
        count += Check(first.Draft == draft && service.Prepared(Day).Single() == draft, "preview preserves exact draft");
        count += Check(service.DiscardReconciliation(first.Token) == AppointmentBillingIssue.None, "discard explicit review");
        count += Check(service.ConfirmReconciliation(first.Token) == AppointmentBillingIssue.InvalidPreview, "discarded token rejected");
        return count + CheckConfirmLifecycle(service, draft);
    }

    private static int CheckConfirmLifecycle(AppointmentBillingPreparationService service, AppointmentBillingDraft draft)
    {
        var count = Check(service.ReviewState(draft) == AppointmentBillingReviewState.NotReviewed, "discard leaves review state unchanged");
        var preview = Preview(service);
        count += Check(service.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.None, "explicit exact-match acknowledgement");
        count += Check(service.ReviewState(draft) == AppointmentBillingReviewState.Reconciled, "acknowledgement retained");
        return count + Check(service.Prepared(Day).Single() == draft, "preparation unchanged")
            + Check(service.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.InvalidPreview, "acknowledgement cannot replay")
            + Check(service.BeginReconciliation(Day, draft.AppointmentId) == AppointmentBillingIssue.AlreadyReconciled, "duplicate acknowledgement denied");
    }

    private static int CheckStaleBeforeReview()
    {
        var reader = new FixtureReader([Seed]);
        var service = NewService(reader);
        var draft = Prepare(service);
        reader.Rows = [Seed with { Status = AppointmentStatus.CheckedIn }];
        var count = Check(service.ReviewState(draft) == AppointmentBillingReviewState.Stale, "noncompleted source marked stale");
        count += Check(service.BeginReconciliation(Day, draft.AppointmentId) == AppointmentBillingIssue.StaleAppointment, "stale source denied before preview");
        return count + Check(service.ReconciliationPreview is null && service.Prepared(Day).Single() == draft, "stale keeps original draft only");
    }

    private static int CheckDriftAfterPreview() => CheckDrift([Seed with { Start = new(10, 0) }])
        + CheckDrift([Seed with { PatientId = "JD-1002" }]) + CheckDrift([Seed with { Chair = 2 }])
        + CheckDrift([Seed with { TreatmentId = "T02" }]) + CheckDrift([Seed with { DurationMinutes = 45 }])
        + CheckDrift([Seed with { Day = Day.AddDays(1) }]) + CheckDrift([Seed, Seed]) + CheckDrift([]);

    private static int CheckDrift(IReadOnlyList<Appointment> changed)
    {
        var reader = new FixtureReader([Seed]);
        var service = NewService(reader);
        var draft = Prepare(service);
        var preview = Preview(service);
        reader.Rows = changed;
        return Check(service.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.StaleAppointment, "changed exact source denied on confirm")
            + Check(service.ReconciliationPreview is null && service.ReviewState(draft) == AppointmentBillingReviewState.Stale, "stale consumes token and cannot acknowledge")
            + Check(service.Prepared(Day).Single() == draft, "original preparation preserved after drift");
    }

    private static int CheckStaleAfterAcknowledgement()
    {
        var reader = new FixtureReader([Seed]);
        var service = NewService(reader);
        var draft = Prepare(service);
        service.ConfirmReconciliation(Preview(service).Token);
        reader.Rows = [Seed with { Chair = 2 }];
        return Check(service.ReviewState(draft) == AppointmentBillingReviewState.Stale, "acknowledgement cannot hide changed source")
            + Check(service.BeginReconciliation(Day, draft.AppointmentId) == AppointmentBillingIssue.StaleAppointment, "changed reviewed source remains stale");
    }

    private static int CheckDuplicateAcknowledgement()
    {
        var reader = new FixtureReader([Seed]);
        var repository = new InMemoryAppointmentBillingRepository();
        var first = NewService(reader, repository);
        var second = NewService(reader, repository);
        var draft = Prepare(first);
        var a = Preview(first);
        var b = Preview(second);
        return Check(first.ConfirmReconciliation(a.Token) == AppointmentBillingIssue.None, "first acknowledgement succeeds")
            + CheckDuplicateSecond(second, b, draft);
    }

    private static int CheckDuplicateSecond(AppointmentBillingPreparationService second, AppointmentBillingPreview preview, AppointmentBillingDraft draft) =>
        Check(second.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.AlreadyReconciled, "shared repository prevents duplicate confirmation")
        + Check(second.ReviewState(draft) == AppointmentBillingReviewState.Reconciled && second.Prepared(Day).Count == 1, "single acknowledged draft");

    private static int CheckReset()
    {
        var service = NewService(new FixtureReader([Seed]));
        Prepare(service);
        var old = Preview(service);
        service.Reset();
        var draft = Prepare(service);
        var next = Preview(service);
        var count = Check(next.Token > old.Token, "reset never reuses preview token");
        count += Check(service.ConfirmReconciliation(old.Token) == AppointmentBillingIssue.InvalidPreview, "old token cannot reconcile new preparation");
        return count + CheckResetAcknowledged(service, next, draft);
    }

    private static int CheckResetAcknowledged(AppointmentBillingPreparationService service, AppointmentBillingPreview preview, AppointmentBillingDraft draft)
    {
        service.ConfirmReconciliation(preview.Token);
        service.Reset();
        var count = Check(service.Prepared(Day).Count == 0 && service.ReconciliationPreview is null, "reset clears acknowledged preparations");
        Prepare(service);
        return count + Check(service.ReviewState(draft) == AppointmentBillingReviewState.NotReviewed, "new session preparation has no old acknowledgement");
    }

    private static int CheckCrossPreview()
    {
        var service = NewService(new FixtureReader([Seed]));
        var draft = Prepare(service);
        var preview = Preview(service);
        service.BeginPreview(Day, "LAB-99");
        var count = Check(service.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.InvalidPreview, "opening preparation invalidates reconciliation token");
        service.BeginReconciliation(Day, draft.AppointmentId);
        return count + Check(service.Preview is null && service.ReconciliationPreview is not null, "only one preview kind can be active");
    }

    private static int CheckCatalogueDrift()
    {
        var catalogue = new ChangingCatalogue();
        var service = new AppointmentBillingPreparationService(new FixtureReader([Seed]), catalogue, new InMemoryAppointmentBillingRepository());
        var draft = Prepare(service);
        var preview = Preview(service);
        catalogue.Item = catalogue.Item with { UnitPrice = catalogue.Item.UnitPrice + 1m };
        return Check(service.ConfirmReconciliation(preview.Token) == AppointmentBillingIssue.StaleAppointment, "catalogue change invalidates exact match")
            + Check(service.Prepared(Day).Single() == draft && service.ReviewState(draft) == AppointmentBillingReviewState.Stale, "original illustrative amount preserved");
    }

    private static int CheckNoAppointmentWrites()
    {
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        var history = service.GetHistory().ToArray();
        var billing = NewService(service);
        Prepare(billing);
        billing.ConfirmReconciliation(Preview(billing).Token);
        return Check(service.GetHistory().SequenceEqual(history), "acknowledgement never writes appointment history")
            + Check(service.GetDay(Day).SequenceEqual(AppointmentFixture.CreateSeed()), "appointment source unchanged");
    }

    private static AppointmentBillingDraft Prepare(AppointmentBillingPreparationService service)
    {
        if (service.BeginPreview(Day, Seed.Id) != AppointmentBillingIssue.None || service.Confirm(service.Preview!.Token) != AppointmentBillingIssue.None)
            throw new InvalidOperationException("Unable to prepare fictional test draft.");
        return service.Prepared(Day).Single();
    }

    private static AppointmentBillingPreview Preview(AppointmentBillingPreparationService service) =>
        service.BeginReconciliation(Day, Seed.Id) == AppointmentBillingIssue.None && service.ReconciliationPreview is { } preview
            ? preview : throw new InvalidOperationException("Unable to open fictional reconciliation test preview.");

    private static AppointmentBillingPreparationService NewService(IAppointmentAgendaReader agenda, IAppointmentBillingRepository? repository = null) =>
        new(agenda, new BillingFixtureCatalogue(), repository ?? new InMemoryAppointmentBillingRepository());

    private static int Check(bool condition, string description) => condition ? 1
        : throw new InvalidOperationException($"V9 billing check failed: {description}");

    private sealed class FixtureReader(IReadOnlyList<Appointment> rows) : IAppointmentAgendaReader
    {
        public IReadOnlyList<Appointment> Rows { get; set; } = rows;
        public IReadOnlyList<Appointment> GetDay(DateOnly day) => Rows;
    }

    private sealed class ChangingCatalogue : IBillingCatalogue
    {
        public BillingCatalogueItem Item { get; set; } = new("T01", "Consultation", 500m);
        public IReadOnlyList<BillingCatalogueItem> Items => [Item];
        public BillingCatalogueItem? Find(string? code) => code == Item.Code ? Item : null;
    }
}
