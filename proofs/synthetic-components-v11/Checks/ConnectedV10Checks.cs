using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Billing;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using SharedAppointmentStatus = Janaki.Proofs.SyntheticComponents.Appointments.AppointmentStatus;

internal static class ConnectedV10Checks
{
    private static DateOnly Day => AppointmentFixture.DemoDay;
    private const ClinicDemoRole Dentist = ClinicDemoRole.Dentist;

    public static int Run()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var appointments = new AppointmentService(new InMemoryAppointmentRepository(), new SharedSyntheticAppointmentPatientDirectory(repository));
        var clinic = new SyntheticPatientService(repository, new SharedSyntheticClinicAppointmentReader(appointments));
        var mobile = new MobileSharedAgendaReadModel(appointments, new SharedSyntheticMobileReadModel(repository));
        var capacity = new AppointmentDayUtilizationReader(appointments);
        return CheckBooking(appointments, capacity, mobile) + CheckFollowUp(appointments, clinic, capacity) + CheckBilling(appointments) + CheckReset(appointments, capacity, mobile);
    }

    private static int CheckBooking(AppointmentService appointments, AppointmentDayUtilizationReader capacity, MobileSharedAgendaReadModel mobile)
    {
        var before = capacity.GetDay(Day)!;
        var result = appointments.ScheduleNext(new AppointmentDraft(Day, new(15, 30), 30, "JD-1001", "T01", 1));
        var after = capacity.GetDay(Day)!;
        var row = mobile.GetDay(Day).Single(item => item.Id == "LAB-05");
        return Require(result.IsSuccess && row.PatientId == "JD-1001" && row.Status == MobileSharedAgendaStatus.Scheduled)
            + Require(after.Scheduled == before.Scheduled + 1 && after.Chairs[0].BookedMinutes == before.Chairs[0].BookedMinutes + 30)
            + Require(after.Chairs[1].BookedMinutes == before.Chairs[1].BookedMinutes && appointments.GetHistory().Count == 5)
            + CheckDashboard(mobile, after);
    }

    private static int CheckDashboard(MobileSharedAgendaReadModel mobile, AppointmentDayUtilization day)
    {
        var state = new MobileWorkspaceState();
        var dashboard = state.SharedAgenda(mobile).Dashboard;
        var count = Require(dashboard.Scheduled == day.Scheduled && dashboard.CheckedIn == day.CheckedIn && dashboard.Completed == day.Completed && dashboard.Cancelled == day.Cancelled);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        var filtered = state.SharedAgenda(mobile).Dashboard;
        return count + Require(filtered.Next is null && filtered.Scheduled == day.Scheduled);
    }

    private static int CheckFollowUp(AppointmentService appointments, SyntheticPatientService clinic, AppointmentDayUtilizationReader capacity)
    {
        var count = Require(appointments.ChangeStatus("LAB-05", SharedAppointmentStatus.CheckedIn).IsSuccess);
        var summary = clinic.GetAppointmentReview(Dentist, "JD-1001", "LAB-05")!;
        var plan = new SyntheticVisitPlanDraftService(clinic);
        var state = new SyntheticVisitPlanDraftState();
        count += Require(state.Open(plan, Dentist, summary, SyntheticVisitPlanTemplate.VisitContext) && state.Review(plan, Dentist, summary));
        count += Require(state.OpenFollowUp(plan, Dentist, summary) && state.AcknowledgeFollowUp(plan, Dentist, summary));
        return count + Require(state.FollowUp == SyntheticFollowUpStage.Acknowledged && appointments.GetHistory().Count == 6)
            + CheckComplete(appointments, capacity, plan, state, summary);
    }

    private static int CheckComplete(AppointmentService appointments, AppointmentDayUtilizationReader capacity,
        SyntheticVisitPlanDraftService plan, SyntheticVisitPlanDraftState state, SyntheticClinicAppointmentSummary summary)
    {
        var before = capacity.GetDay(Day)!;
        var count = Require(appointments.ChangeStatus("LAB-05", SharedAppointmentStatus.Completed).IsSuccess);
        var after = capacity.GetDay(Day)!;
        return count + Require(!state.Reconcile(plan, Dentist, summary) && state.FollowUp == SyntheticFollowUpStage.None)
            + Require(after.CheckedIn == before.CheckedIn - 1 && after.Completed == before.Completed + 1)
            + Require(after.Chairs[0].BookedMinutes == before.Chairs[0].BookedMinutes && appointments.GetHistory().Count == 7);
    }

    private static int CheckBilling(AppointmentService appointments)
    {
        var billing = new AppointmentBillingPreparationService(appointments, new BillingFixtureCatalogue(), new InMemoryAppointmentBillingRepository());
        var before = billing.GetDailySummary(Day)!;
        var count = Require(before.EligibleCount == 2 && before.PreparedCount == 0 && before.EligibleTotal == 1000m);
        count += Require(billing.BeginPreview(Day, "LAB-05") == AppointmentBillingIssue.None);
        count += Require(billing.Confirm(billing.Preview!.Token) == AppointmentBillingIssue.None);
        return count + CheckBillingReview(appointments, billing);
    }

    private static int CheckBillingReview(AppointmentService appointments, AppointmentBillingPreparationService billing)
    {
        var prepared = billing.GetDailySummary(Day)!;
        var count = Require(prepared.EligibleCount == 1 && prepared.PreparedCount == 1 && prepared.NotReviewedCount == 1);
        count += Require(billing.BeginReconciliation(Day, "LAB-05") == AppointmentBillingIssue.None);
        count += Require(billing.ConfirmReconciliation(billing.ReconciliationPreview!.Token) == AppointmentBillingIssue.None);
        var reviewed = billing.GetDailySummary(Day)!;
        count += Require(reviewed.ReconciledCount == 1 && reviewed.ReconciledTotal == 500m && reviewed.StaleCount == 0);
        billing.Reset();
        return count + Require(billing.GetDailySummary(Day)!.PreparedCount == 0 && appointments.GetHistory().Count == 7);
    }
    private static int CheckReset(AppointmentService appointments, AppointmentDayUtilizationReader capacity, MobileSharedAgendaReadModel mobile)
    {
        appointments.Reset();
        var day = capacity.GetDay(Day)!;
        return Require(day.Chairs[0].BookedMinutes == 95 && day.Chairs[1].BookedMinutes == 45)
            + Require(mobile.GetDay(Day).Count == 4 && mobile.GetDay(Day).All(row => row.Id != "LAB-05"))
            + Require(appointments.GetHistory().Count == 4);
    }

    private static int Require(bool condition) => condition ? 1 : throw new InvalidOperationException("Connected V10 synthetic workflow check failed.");
}
