using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Billing;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using SharedAppointmentStatus = Janaki.Proofs.SyntheticComponents.Appointments.AppointmentStatus;

internal static class ConnectedV9Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;

    public static int Run()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var directory = new SharedSyntheticAppointmentPatientDirectory(repository);
        var appointments = new AppointmentService(new InMemoryAppointmentRepository(), directory);
        var clinic = new SyntheticPatientService(repository, new SharedSyntheticClinicAppointmentReader(appointments));
        var mobileDirectory = new SharedSyntheticMobileReadModel(repository);
        var mobile = new MobileSharedAgendaReadModel(appointments, mobileDirectory);
        return BookSuggested(appointments, directory) + OpenMobile(mobile, mobileDirectory) + ReviewVisit(appointments, clinic);
    }

    private static int BookSuggested(AppointmentService appointments, SharedSyntheticAppointmentPatientDirectory directory)
    {
        var waiting = new WaitingListService(new InMemoryWaitingListRepository(), directory);
        var count = Require(waiting.Add(Day, "JD-1001", "T01") == WaitingListResult.Added);
        var candidate = waiting.GetDay(Day).Single();
        var service = new AppointmentSlotSuggestionService(appointments, directory, waiting);
        var choice = service.ForWaiting(candidate, new TimeOnly(15, 30))[0];
        count += Require(choice.PatientId == "JD-1001" && choice.Start == new TimeOnly(15, 30) && appointments.GetHistory().Count == 4);
        var result = new WaitingListBookingService(waiting, appointments).Confirm(candidate, choice);
        return count + Require(result.IsSuccess && result.Value?.Id == "LAB-05" && waiting.GetDay(Day).Count == 0);
    }

    private static int OpenMobile(MobileSharedAgendaReadModel model, SharedSyntheticMobileReadModel directory)
    {
        var state = new MobileWorkspaceState();
        var row = model.GetDay(Day).Single(item => item.Id == "LAB-05");
        return Require(state.OpenSharedScheduledPatient(row, model, directory) && state.SelectedPatientId == "JD-1001")
            + Require(state.SharedProfileAppointmentId == "LAB-05" && state.ReturnToSchedule())
            + Require(state.SharedProfileAppointmentId is null && state.PatientQuery == "");
    }

    private static int ReviewVisit(AppointmentService appointments, SyntheticPatientService clinic)
    {
        var count = Require(clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-05") is null);
        count += Require(appointments.ChangeStatus("LAB-05", SharedAppointmentStatus.CheckedIn).IsSuccess);
        var summary = clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-05")!;
        var plan = new SyntheticVisitPlanDraftService(clinic);
        var state = new SyntheticVisitPlanDraftState();
        count += Require(state.Open(plan, Dentist, summary, SyntheticVisitPlanTemplate.VisitContext) && state.Review(plan, Dentist, summary));
        return count + Require(appointments.GetHistory().Count == 6) + CompleteVisit(appointments, plan, state, summary);
    }

    private static int CompleteVisit(AppointmentService appointments, SyntheticVisitPlanDraftService plan,
        SyntheticVisitPlanDraftState state, SyntheticClinicAppointmentSummary summary)
    {
        var billing = new AppointmentBillingPreparationService(appointments, new BillingFixtureCatalogue(), new InMemoryAppointmentBillingRepository());
        var count = Require(billing.BeginPreview(Day, "LAB-05") == AppointmentBillingIssue.NotEligible);
        count += Require(appointments.ChangeStatus("LAB-05", SharedAppointmentStatus.Completed).IsSuccess);
        count += Require(!state.Review(plan, Dentist, summary) && state.Draft is null);
        count += Require(billing.BeginPreview(Day, "LAB-05") == AppointmentBillingIssue.None);
        return count + Require(billing.Confirm(billing.Preview!.Token) == AppointmentBillingIssue.None && billing.Prepared(Day).Single().Total == 500m)
            + ReconcileBill(billing, appointments);
    }

    private static int ReconcileBill(AppointmentBillingPreparationService billing, AppointmentService appointments)
    {
        var draft = billing.Prepared(Day).Single();
        var count = Require(billing.ReviewState(draft) == AppointmentBillingReviewState.NotReviewed);
        count += Require(billing.BeginReconciliation(Day, "LAB-05") == AppointmentBillingIssue.None);
        count += Require(billing.ConfirmReconciliation(billing.ReconciliationPreview!.Token) == AppointmentBillingIssue.None);
        return count + Require(billing.ReviewState(draft) == AppointmentBillingReviewState.Reconciled && appointments.GetHistory().Count == 7);
    }

    private static int Require(bool condition) => condition ? 1 : throw new InvalidOperationException("Connected V9 synthetic check failed.");
}
