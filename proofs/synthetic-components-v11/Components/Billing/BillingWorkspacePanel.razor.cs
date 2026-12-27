using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public partial class BillingWorkspacePanel
{
    [Parameter] public IBillingDraftService DraftService { get; set; } =
        new BillingDraftService(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());

    [Parameter] public IAppointmentBillingPreparationService? AppointmentPreparation { get; set; }

    private string selectedCode = "T01";
    private int quantity = 1;
    private string feedback = "Draft is in memory only. Reload clears demo changes.";
    private ElementReference previewHeading;
    private ElementReference reviewButton;
    private bool focusPreview;
    private bool focusReview;

    private void Add()
    {
        var issue = DraftService.Add(selectedCode, quantity);
        UpdateFeedback(issue, "Fictional draft item added.");
    }

    private void Remove(string code) => UpdateFeedback(DraftService.Remove(code), "Fictional draft item removed.");

    private void Reset()
    {
        DraftService.Reset();
        UpdateFeedback(BillingDraftIssue.None, "Fictional draft reset.");
    }

    private void Review() => UpdateReview(DraftService.BeginReview(), "Fictional draft review opened. No invoice has been issued.");

    private void CompleteReview(long token) =>
        UpdateReview(DraftService.CompleteReview(token), "Fictional review complete. No invoice has been issued.");

    private void ReopenReview(long token) =>
        UpdateReview(DraftService.ReopenReview(token), "Fictional review reopened. Previous completion marker cleared.");

    private void DiscardReview(long token)
    {
        var issue = DraftService.DiscardReview(token);
        UpdateFeedback(issue, "Fictional review discarded. Draft lines retained.");
        focusReview = issue == BillingDraftIssue.None;
    }

    private void UpdateReview(BillingDraftIssue issue, string success)
    {
        UpdateFeedback(issue, success);
        focusPreview = issue == BillingDraftIssue.None;
    }

    private void UpdateFeedback(BillingDraftIssue issue, string success)
    {
        focusPreview = focusReview = false;
        feedback = issue == BillingDraftIssue.None ? success : IssueLabel(issue);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusPreview) await previewHeading.FocusAsync();
        if (focusReview) await reviewButton.FocusAsync();
        focusPreview = false;
        focusReview = false;
    }

    private static string StageLabel(BillingReviewStage stage) => stage switch
    {
        BillingReviewStage.InReview => "In review",
        BillingReviewStage.ReviewComplete => "Review complete (fictional only)",
        _ => "Draft"
    };

    private static string FormatNpr(decimal amount) =>
        $"NPR {amount.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string IssueLabel(BillingDraftIssue issue) => issue switch
    {
        BillingDraftIssue.UnknownItem => "Choose an item from the fictional catalogue.",
        BillingDraftIssue.InvalidQuantity => "Choose a quantity between 1 and 10.",
        BillingDraftIssue.QuantityLimit => "The total quantity of this item would exceed 10.",
        BillingDraftIssue.LineNotFound => "The fictional line was not found.",
        BillingDraftIssue.EmptyDraft => "Add a fictional line before review.",
        BillingDraftIssue.InvalidReviewTransition => "The fictional review has changed. Check the current draft.",
        _ => "No change was made."
    };
}

