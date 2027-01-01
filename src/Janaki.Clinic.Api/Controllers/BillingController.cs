using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/billing")]
public sealed class BillingController(IBillingManagementPort billing) : ControllerBase
{
    [HttpGet("patients/{patientId:guid}/invoices")]
    public Task<IActionResult> ListPatientInvoicesAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await billing.ListPatientInvoicesAsync(ActorId(), patientId, ct)));

    [HttpGet("invoices/{invoiceId:guid}")]
    public Task<IActionResult> GetInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        HandleAsync(async () =>
        {
            var invoice = await billing.GetInvoiceAsync(ActorId(), invoiceId, ct);
            return invoice is null ? NotFound(new { error = "not_found" }) : Ok(invoice);
        });

    [HttpPost("invoices")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreateInvoiceAsync([FromBody] CreateInvoiceRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await billing.CreateInvoiceAsync(ActorId(), request, ct),
            d => $"/api/v1/billing/invoices/{d.InvoiceId}"));

    [HttpPost("invoices/{invoiceId:guid}/issue")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> IssueInvoiceAsync(Guid invoiceId, [FromBody] IssueInvoiceRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await billing.IssueInvoiceAsync(ActorId(), invoiceId, request, ct)));

    [HttpPost("payments")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RecordPaymentAsync([FromBody] RecordPaymentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await billing.RecordPaymentAsync(ActorId(), request, ct),
            d => $"/api/v1/billing/invoices/{d.InvoiceId}"));

    [HttpPost("payments/{paymentId:guid}/reconcile")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ReconcilePaymentAsync(Guid paymentId, [FromBody] ReconcilePaymentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await billing.ReconcilePendingPaymentAsync(ActorId(), paymentId, request, ct)));

    [HttpPost("adjustments")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RequestAdjustmentAsync([FromBody] RequestBillingAdjustmentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await billing.RequestAdjustmentAsync(ActorId(), request, ct),
            d => $"/api/v1/billing/invoices/{d.InvoiceId}"));

    [HttpPost("adjustments/{adjustmentId:guid}/decide")]
    [Authorize(Policy = ClinicPermissions.BillingDiscountOrReversal)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> DecideAdjustmentAsync(Guid adjustmentId, [FromBody] DecideBillingAdjustmentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await billing.DecideAdjustmentAsync(ActorId(), adjustmentId, request, ct)));

    [HttpGet("invoices/{invoiceId:guid}/receipt")]
    public Task<IActionResult> GetReceiptAsync(Guid invoiceId, CancellationToken ct) =>
        HandleAsync(async () =>
        {
            var receipt = await billing.GetReceiptAsync(ActorId(), invoiceId, ct);
            return receipt is null ? NotFound(new { error = "not_found" }) : Ok(receipt);
        });

    [HttpGet("summary")]
    public Task<IActionResult> GetSummaryAsync([FromQuery] DateOnly clinicDate, CancellationToken ct) =>
        HandleAsync(async () => Ok(await billing.GetDailySummaryAsync(ActorId(), clinicDate, ct)));

    [HttpGet("reports/range")]
    public Task<IActionResult> GetDateRangeReportAsync(
        [FromQuery] DateOnly fromDate, [FromQuery] DateOnly toDate, CancellationToken ct) =>
        HandleAsync(async () => Ok(await billing.GetDateRangeReportAsync(ActorId(), fromDate, toDate, ct)));

    [HttpGet("patients/{patientId:guid}/statement")]
    public Task<IActionResult> GetPatientStatementAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await billing.GetPatientStatementAsync(ActorId(), patientId, ct)));

    [HttpPost("export-manifest")]
    [Authorize(Policy = ClinicPermissions.ExportFull)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> BuildExportManifestAsync([FromBody] StepUpMfaRequest request, CancellationToken ct) =>
        HandleAsync(async () => Ok(await billing.BuildProtectedExportManifestAsync(ActorId(), request.StepUpMfaCode, ct)));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = "billing_access_denied", detail = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = "invalid_billing_request", detail = ex.Message }); }
    }

    private ObjectResult MapMutation<T>(BillingMutationResult<T> result, Func<T, string>? createdLocation = null) =>
        result.Outcome switch
        {
            "accepted" when createdLocation is not null && result.Data is not null => Created(createdLocation(result.Data), result.Data),
            "accepted" or "idempotent_replay" => Ok(result.Data),
            "not_found" or "patient_not_found" or "invoice_not_found" => NotFound(new { error = result.Outcome, detail = result.Detail }),
            "validation_failed" or "integrity_check_failed" => BadRequest(new { error = result.Outcome, detail = result.Detail }),
            var o when o.StartsWith("invalid_", StringComparison.Ordinal) => BadRequest(new { error = o, detail = result.Detail }),
            var o when o.Contains("forbidden", StringComparison.Ordinal) => StatusCode(403, new { error = o, detail = result.Detail }),
            _ => Conflict(new { error = result.Outcome, detail = result.Detail })
        };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
