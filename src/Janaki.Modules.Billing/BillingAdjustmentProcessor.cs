using Janaki.Contracts;

namespace Janaki.Modules.Billing;

internal sealed class BillingAdjustmentProcessor(
    IBillingRepository repository,
    BillingAuthorizationGuard guard,
    IClinicTransactionScope transaction,
    IClinicClock clock)
{
    public async Task<BillingMutationResult<BillingAdjustmentDto>> RequestAsync(
        Guid actorAccountId, RequestBillingAdjustmentRequest request, CancellationToken ct)
    {
        await guard.RequireAnyPermissionAsync(
            actorAccountId, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.BillingDiscountOrReversal,
            "billing.adjustment.request", request.AdjustmentId.ToString(), ct);
        var validationError = await ValidateRequestAsync(request, ct);
        if (validationError is not null)
        {
            return await FinishAsync(actorAccountId, "billing.adjustment.request", request.AdjustmentId, validationError, null, ct);
        }
        return await InsertAdjustmentAsync(actorAccountId, request, ct);
    }

    public async Task<BillingMutationResult<BillingAdjustmentDto>> DecideAsync(
        Guid actorAccountId, Guid adjustmentId, DecideBillingAdjustmentRequest request, CancellationToken ct)
    {
        await guard.RequirePermissionAsync(
            actorAccountId, ClinicPermissions.BillingDiscountOrReversal,
            "billing.adjustment.decide", adjustmentId.ToString(), ct);
        var adjustment = await repository.FindAdjustmentAsync(adjustmentId, ct);
        if (adjustment is null)
        {
            return await FinishAsync(actorAccountId, "billing.adjustment.decide", adjustmentId, "not_found", null, ct);
        }
        return await transaction.ExecuteAsync(token => DecideLockedAsync(actorAccountId, adjustment, request, token), ct);
    }

    // Two approvers wait for each other here, so an approval can take effect only once.
    private async Task<BillingMutationResult<BillingAdjustmentDto>> DecideLockedAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, DecideBillingAdjustmentRequest request, CancellationToken ct)
    {
        await repository.FindInvoiceForUpdateAsync(adjustment.InvoiceId, ct);
        var current = await repository.FindAdjustmentAsync(adjustment.AdjustmentId, ct);
        return await ProcessDecisionAsync(actorAccountId, current!, request, ct);
    }

    private async Task<string?> ValidateRequestAsync(RequestBillingAdjustmentRequest request, CancellationToken ct)
    {
        if (request.AdjustmentId == Guid.Empty) return "invalid_adjustment";
        if (string.IsNullOrWhiteSpace(request.Reason)) return "reason_required";
        var invoice = await repository.FindInvoiceAsync(request.InvoiceId, ct);
        if (invoice is null) return "invoice_not_found";
        return await ValidateByTypeAsync(invoice, request, ct);
    }

    private Task<string?> ValidateByTypeAsync(InvoiceRecord invoice, RequestBillingAdjustmentRequest request, CancellationToken ct) =>
        request.AdjustmentType switch
        {
            BillingAdjustmentType.Discount => Task.FromResult(ValidateDiscount(invoice, request.AmountNpr)),
            BillingAdjustmentType.Reversal => ValidateReversalAsync(invoice, request, ct),
            BillingAdjustmentType.VoidInvoice => Task.FromResult(ValidateVoid(invoice, request.AmountNpr)),
            _ => Task.FromResult<string?>("invalid_adjustment_type")
        };

    private static string? ValidateDiscount(InvoiceRecord invoice, decimal amountNpr)
    {
        if (invoice.Status == InvoiceStatus.Voided) return "invalid_state";
        var amount = BillingMoneyRules.RoundNpr(amountNpr);
        if (amount <= 0m) return "invalid_amount";
        return invoice.DiscountTotalNpr + amount > invoice.SubtotalNpr ? "discount_exceeds_subtotal" : null;
    }

    private async Task<string?> ValidateReversalAsync(InvoiceRecord invoice, RequestBillingAdjustmentRequest request, CancellationToken ct)
    {
        if (!request.TargetPaymentId.HasValue) return "invalid_target_payment";
        var payment = await repository.FindPaymentAsync(request.TargetPaymentId.Value, ct);
        if (payment is null || payment.InvoiceId != invoice.InvoiceId || payment.Status != PaymentStatus.Accepted)
        {
            return "invalid_target_payment";
        }
        var amount = BillingMoneyRules.RoundNpr(request.AmountNpr);
        return amount <= 0m || amount > payment.AmountNpr - payment.ReversedNpr ? "invalid_amount" : null;
    }

    private static string? ValidateVoid(InvoiceRecord invoice, decimal amountNpr)
    {
        if (invoice.Status == InvoiceStatus.Voided) return "invalid_state";
        return BillingMoneyRules.RoundNpr(amountNpr) < 0m ? "invalid_amount" : null;
    }

    private async Task<BillingMutationResult<BillingAdjustmentDto>> InsertAdjustmentAsync(
        Guid actorAccountId, RequestBillingAdjustmentRequest request, CancellationToken ct)
    {
        var record = new BillingAdjustmentRecord(
            request.AdjustmentId, request.InvoiceId, request.TargetPaymentId, request.AdjustmentType,
            BillingMoneyRules.RoundNpr(request.AmountNpr), request.Reason.Trim(),
            BillingAdjustmentStatus.PendingApproval, actorAccountId, clock.UtcNow, null, null, null);
        var inserted = await repository.TryInsertAdjustmentAsync(record, ct);
        var outcome = inserted ? "accepted" : "conflict";
        return await FinishAsync(actorAccountId, "billing.adjustment.request", record.AdjustmentId, outcome,
            inserted ? BillingMoneyRules.ToAdjustmentDto(record) : null, ct);
    }

    private async Task<BillingMutationResult<BillingAdjustmentDto>> ProcessDecisionAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, DecideBillingAdjustmentRequest request, CancellationToken ct)
    {
        if (adjustment.Status != BillingAdjustmentStatus.PendingApproval)
        {
            return await FinishAsync(actorAccountId, "billing.adjustment.decide", adjustment.AdjustmentId, "invalid_state", null, ct);
        }
        if (adjustment.RequestedByAccountId == actorAccountId)
        {
            return await FinishAsync(actorAccountId, "billing.adjustment.decide", adjustment.AdjustmentId,
                "self_approval_forbidden", BillingMoneyRules.ToAdjustmentDto(adjustment), ct);
        }
        return request.Approve
            ? await ApproveAsync(actorAccountId, adjustment, request.DecisionNote, ct)
            : await RejectAsync(actorAccountId, adjustment, request.DecisionNote, ct);
    }

    private async Task<BillingMutationResult<BillingAdjustmentDto>> ApproveAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, string note, CancellationToken ct)
    {
        var effectError = await ApplyApprovedEffectAsync(actorAccountId, adjustment, note, ct);
        if (effectError is not null)
        {
            return await FinishAsync(actorAccountId, "billing.adjustment.decide", adjustment.AdjustmentId, effectError, null, ct);
        }
        return await PersistDecisionAsync(actorAccountId, adjustment, BillingAdjustmentStatus.Approved, note, ct);
    }

    private Task<BillingMutationResult<BillingAdjustmentDto>> RejectAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, string note, CancellationToken ct) =>
        PersistDecisionAsync(actorAccountId, adjustment, BillingAdjustmentStatus.Rejected, note, ct);

    private Task<string?> ApplyApprovedEffectAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, string note, CancellationToken ct) =>
        adjustment.AdjustmentType switch
        {
            BillingAdjustmentType.Discount => ApplyDiscountAsync(adjustment, ct),
            BillingAdjustmentType.Reversal => ApplyReversalAsync(actorAccountId, adjustment, note, ct),
            BillingAdjustmentType.VoidInvoice => ApplyVoidAsync(adjustment, ct),
            _ => Task.FromResult<string?>("invalid_adjustment_type")
        };

    private async Task<string?> ApplyDiscountAsync(BillingAdjustmentRecord adjustment, CancellationToken ct)
    {
        var invoice = await repository.FindInvoiceAsync(adjustment.InvoiceId, ct);
        if (invoice is null || invoice.Status == InvoiceStatus.Voided) return "invalid_state";
        var newDiscount = BillingMoneyRules.RoundNpr(invoice.DiscountTotalNpr + adjustment.AmountNpr);
        if (newDiscount > invoice.SubtotalNpr) return "discount_exceeds_subtotal";
        var updated = invoice with
        {
            DiscountTotalNpr = newDiscount,
            NetTotalNpr = BillingMoneyRules.RoundNpr(invoice.SubtotalNpr - newDiscount),
            RowVersion = invoice.RowVersion + 1
        };
        return await repository.TryUpdateInvoiceAsync(updated, invoice.RowVersion, ct) ? null : "conflict";
    }

    private async Task<string?> ApplyReversalAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, string note, CancellationToken ct)
    {
        if (!adjustment.TargetPaymentId.HasValue) return "invalid_target_payment";
        var payment = await repository.FindPaymentAsync(adjustment.TargetPaymentId.Value, ct);
        if (payment is null || payment.InvoiceId != adjustment.InvoiceId || payment.Status != PaymentStatus.Accepted)
        {
            return "invalid_target_payment";
        }
        return await ReversePaymentAsync(actorAccountId, payment, adjustment.AmountNpr, note, ct);
    }

    // A partial reversal leaves the payment accepted; the approved adjustment itself lowers its value.
    private async Task<string?> ReversePaymentAsync(
        Guid actorAccountId, PaymentRecord payment, decimal amountNpr, string note, CancellationToken ct)
    {
        var remaining = payment.AmountNpr - payment.ReversedNpr;
        if (amountNpr > remaining) return "invalid_amount";
        if (amountNpr < remaining) return null;
        var ok = await repository.TryUpdatePaymentStatusAsync(
            payment.PaymentId, PaymentStatus.Accepted, PaymentStatus.Reversed, actorAccountId, clock.UtcNow, note, ct);
        return ok ? null : "conflict";
    }

    private async Task<string?> ApplyVoidAsync(BillingAdjustmentRecord adjustment, CancellationToken ct)
    {
        var invoice = await repository.FindInvoiceAsync(adjustment.InvoiceId, ct);
        if (invoice is null || invoice.Status == InvoiceStatus.Voided) return "invalid_state";
        var payments = await repository.ListPaymentsByInvoiceAsync(invoice.InvoiceId, ct);
        if (payments.Any(p => p.Status == PaymentStatus.Accepted)) return "cannot_void_paid_invoice";
        var updated = invoice with { Status = InvoiceStatus.Voided, RowVersion = invoice.RowVersion + 1 };
        return await repository.TryUpdateInvoiceAsync(updated, invoice.RowVersion, ct) ? null : "conflict";
    }

    private async Task<BillingMutationResult<BillingAdjustmentDto>> PersistDecisionAsync(
        Guid actorAccountId, BillingAdjustmentRecord adjustment, string newStatus, string note, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var saved = await repository.TryDecideAdjustmentAsync(adjustment.AdjustmentId, newStatus, actorAccountId, now, note, ct);
        // The effect is already written in this transaction, so leaving by exception rolls it back.
        if (!saved) throw new InvalidOperationException("billing_decision_not_saved");
        var updated = adjustment with { Status = newStatus, DecidedByAccountId = actorAccountId, DecidedUtc = now, DecisionNote = note };
        return await FinishAsync(actorAccountId, "billing.adjustment.decide", adjustment.AdjustmentId,
            "accepted", BillingMoneyRules.ToAdjustmentDto(updated), ct);
    }

    private async Task<BillingMutationResult<BillingAdjustmentDto>> FinishAsync(
        Guid actorAccountId, string action, Guid adjustmentId, string outcome, BillingAdjustmentDto? data, CancellationToken ct)
    {
        await guard.AuditAsync(actorAccountId, action, "billing_adjustment", adjustmentId.ToString(), outcome, ct);
        return new BillingMutationResult<BillingAdjustmentDto>(outcome, data);
    }
}
