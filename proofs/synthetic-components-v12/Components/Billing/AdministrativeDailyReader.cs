using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public sealed record AdministrativeDailyReview(AppointmentDayUtilization Agenda, AppointmentBillingDailySummary Billing)
{
    public DateOnly Day => Agenda.Day;
    public int AppointmentTotal => Agenda.Scheduled + Agenda.CheckedIn + Agenda.Completed + Agenda.Cancelled;
    public int BillingAttention => Billing.EligibleCount + Billing.NotReviewedCount + Billing.StaleCount;
}

public interface IAdministrativeDailyReader
{
    AdministrativeDailyReview? GetDay(DateOnly day);
}

/// <summary>Two read-only projections of a single-session fictional agenda; not a durable or atomic report.</summary>
public sealed class AdministrativeDailyReader(IAppointmentDayUtilizationReader appointments, IAppointmentBillingDailyReader billing) : IAdministrativeDailyReader
{
    public AdministrativeDailyReview? GetDay(DateOnly day)
    {
        if (!AppointmentFixture.IsDemoDay(day)) return null;
        var agenda = appointments.GetDay(day);
        var summary = billing.GetDailySummary(day);
        return agenda?.Day == day && summary?.Day == day ? new(agenda, summary) : null;
    }
}
