using System.Globalization;
using Janaki.Proofs.SyntheticComponents.Appointments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public partial class AppointmentBillingLab : IDisposable
{
    [Parameter, EditorRequired] public IAppointmentBillingPreparationService Service { get; set; } = default!;

    private DateOnly day = AppointmentFixture.DemoDay;
    private string feedback = "No charges or invoices are created.";
    private ElementReference previewElement, reconciliationElement;
    private long? ownedReviewToken;
    private bool focusReconciliation;
    private ElementReference feedbackElement;
    private bool focusPreview;
    private bool focusFeedback;

    private void ChangeDay(ChangeEventArgs args)
    {
        if (!DateOnly.TryParseExact(args.Value?.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)) return;
        if (!AppointmentFixture.IsDemoDay(value)) return;
        if (Service.Preview is { } preview) Service.Discard(preview.Token);
        CloseOwnedReview();
        day = value;
        feedback = "Showing selected fictional day.";
    }

    private void Begin(string id)
    {
        CloseOwnedReview();
        var issue = Service.BeginPreview(day, id);
        UpdateFeedback(issue, "Preview ready. Confirm separately to prepare a draft.");
        focusPreview = issue == AppointmentBillingIssue.None;
    }

    private void Confirm(long token) => UpdateAfterPreview(Service.Confirm(token), "Fictional draft prepared. No invoice or charge created.");

    private void Discard(long token) => UpdateAfterPreview(Service.Discard(token), "Preview discarded. No draft prepared.");

    private void BeginReconciliation(string id)
    {
        CloseOwnedReview();
        var issue = Service.BeginReconciliation(day, id);
        ownedReviewToken = Service.ReconciliationPreview?.Token;
        focusReconciliation = issue == AppointmentBillingIssue.None;
        UpdateFeedback(issue, "Exact fictional match ready to acknowledge.");
    }

    private void ConfirmReconciliation(long token)
    {
        ownedReviewToken = null;
        UpdateAfterPreview(Service.ConfirmReconciliation(token), "Fictional draft reconciled. No invoice or charge created.");
    }

    private void DiscardReconciliation(long token)
    {
        ownedReviewToken = null;
        UpdateAfterPreview(Service.DiscardReconciliation(token), "Reconciliation review discarded. Draft unchanged.");
    }

    private void CloseOwnedReview()
    {
        if (ownedReviewToken is { } token) Service.DiscardReconciliation(token);
        ownedReviewToken = null;
    }

    public void Dispose()
    {
        CloseOwnedReview();
        GC.SuppressFinalize(this);
    }

    private static string ReviewLabel(AppointmentBillingReviewState state) => state switch
    {
        AppointmentBillingReviewState.NotReviewed => "Not reviewed",
        AppointmentBillingReviewState.Reconciled => "Reconciled - fictional only",
        _ => "Stale - completed appointment no longer matches; review unavailable"
    };

    private void UpdateAfterPreview(AppointmentBillingIssue issue, string success)
    {
        UpdateFeedback(issue, success);
        focusFeedback = true;
    }

    private void UpdateFeedback(AppointmentBillingIssue issue, string success) => feedback = issue switch
    {
        AppointmentBillingIssue.None => success,
        AppointmentBillingIssue.Duplicate => "A draft is already prepared for this exact appointment ID.",
        AppointmentBillingIssue.NotEligible => "This appointment is not eligible. Choose a completed appointment.",
        AppointmentBillingIssue.StaleAppointment => "The appointment changed. Open a fresh preview.",
        AppointmentBillingIssue.AlreadyReconciled => "This exact fictional draft is already reconciled.",
        _ => "This preview is no longer current. Open a fresh preview."
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusPreview) await previewElement.FocusAsync();
        if (focusReconciliation) await reconciliationElement.FocusAsync();
        if (focusFeedback) await feedbackElement.FocusAsync();
        focusPreview = focusFeedback = focusReconciliation = false;
    }

    private static string DateLabel(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string TimeLabel(TimeOnly value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string FormatNpr(decimal amount) => $"NPR {amount.ToString("N2", CultureInfo.InvariantCulture)}";
}




