using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class BillingModuleTests
{
    [Fact]
    public async Task RegistersModuleDescriptorAndManagementPort()
    {
        var h = new BillingTestHarness();
        var status = await h.Descriptor.GetStatusAsync(CancellationToken.None);
        Assert.Equal("Billing", status.ModuleName);
        Assert.Equal("billing", status.SchemaName);
        Assert.True(status.IsRegistered);
    }

    [Fact]
    public async Task NepalFirstScenarioCashPendingBankReconcileAndOverpaymentHold()
    {
        var h = new BillingTestHarness();
        var inv = await h.CreateAndIssueInvoiceAsync(9000m);
        Assert.Equal("JDC-20270101-0001", inv.SerialNumber);
        Assert.Equal(9000m, inv.ConfirmedDueNpr);
        await VerifyCashAndPendingBankAsync(h, inv.InvoiceId);
        await VerifyOverpaymentHoldAsync(h, inv.InvoiceId);
    }

    [Fact]
    public async Task IdempotentReplayReturnsExistingPaymentAndTamperIsRejected()
    {
        var h = new BillingTestHarness();
        var inv = await h.CreateAndIssueInvoiceAsync(5000m);
        var opId = Guid.NewGuid();
        var first = await RecordCashAsync(h, inv.InvoiceId, opId, "hash-A", 1000m);
        var replay = await RecordCashAsync(h, inv.InvoiceId, opId, "hash-A", 1000m);
        var tamper = await RecordCashAsync(h, inv.InvoiceId, opId, "hash-TAMPERED", 2000m);
        Assert.Equal("idempotent_replay", replay.Outcome);
        Assert.Equal(first.Data!.PaymentId, replay.Data!.PaymentId);
        Assert.Equal("payload_hash_mismatch", tamper.Outcome);
        Assert.Contains(h.Audit.Entries, e => e.Outcome == "payload_hash_mismatch");
    }

    [Fact]
    public async Task ExactNprRoundingAndLineValidationEnforced()
    {
        var h = new BillingTestHarness();
        var line = new InvoiceLineItemInput(Guid.NewGuid(), null, "Scaling", 3, 333.335m);
        var created = await h.Port.CreateInvoiceAsync(
            h.ReceptionistId, new CreateInvoiceRequest(Guid.NewGuid(), h.PatientId, null, [line]), CancellationToken.None);
        Assert.Equal("accepted", created.Outcome);
        Assert.Equal(333.34m, created.Data!.Lines[0].UnitPriceNpr);
        Assert.Equal(1000.02m, created.Data.NetTotalNpr);
    }

    [Fact]
    public async Task RejectsDraftPaymentAndMissingQrReference()
    {
        var h = new BillingTestHarness();
        var line = new InvoiceLineItemInput(Guid.NewGuid(), null, "Checkup", 1, 1500m);
        var draft = await h.Port.CreateInvoiceAsync(h.ReceptionistId, new CreateInvoiceRequest(Guid.NewGuid(), h.PatientId, null, [line]), CancellationToken.None);
        var onDraft = await RecordCashAsync(h, draft.Data!.InvoiceId, Guid.NewGuid(), "h1", 500m);
        var noRef = await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "h2", draft.Data.InvoiceId, PaymentMethod.NepalQr, 500m), CancellationToken.None);
        Assert.Equal("invoice_not_issued", onDraft.Outcome);
        Assert.Equal("reference_required", noRef.Outcome);
    }

    [Fact]
    public async Task MakerCheckerDeniesSelfApprovalAndAppliesDiscount()
    {
        var h = new BillingTestHarness();
        var inv = await h.CreateAndIssueInvoiceAsync(4000m);
        var req = new RequestBillingAdjustmentRequest(Guid.NewGuid(), inv.InvoiceId, null, BillingAdjustmentType.Discount, 500m, "Senior citizen courtesy");
        var requested = await h.Port.RequestAdjustmentAsync(h.DualRoleId, req, CancellationToken.None);
        var selfApprove = await h.Port.DecideAdjustmentAsync(h.DualRoleId, requested.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Self"), CancellationToken.None);
        var checkerApprove = await h.Port.DecideAdjustmentAsync(h.OwnerId, requested.Data.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Verified"), CancellationToken.None);
        var refreshed = await h.Port.GetInvoiceAsync(h.ReceptionistId, inv.InvoiceId, CancellationToken.None);
        Assert.Equal("self_approval_forbidden", selfApprove.Outcome);
        Assert.Equal("accepted", checkerApprove.Outcome);
        Assert.Equal(3500m, refreshed!.NetTotalNpr);
    }

    [Fact]
    public async Task ReversalRestoresDueAndVoidRequiresZeroAcceptedPayments()
    {
        var h = new BillingTestHarness();
        var inv = await h.CreateAndIssueInvoiceAsync(2000m);
        var pay = await h.Port.RecordPaymentAsync(
            h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "h-cash", inv.InvoiceId, PaymentMethod.Cash, 2000m), CancellationToken.None);
        await VerifyVoidBlockedWhilePaidAsync(h, inv.InvoiceId);
        await VerifyReversalAndVoidSucceededAsync(h, inv.InvoiceId, pay.Data!.PaymentId);
    }

    [Fact]
    public async Task RbacNegativesDenyUnauthorizedAndInactiveActorsWithAudit()
    {
        var h = new BillingTestHarness();
        var line = new InvoiceLineItemInput(Guid.NewGuid(), null, "X-Ray", 1, 800m);
        var createReq = new CreateInvoiceRequest(Guid.NewGuid(), h.PatientId, null, [line]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.CreateInvoiceAsync(h.DentistId, createReq, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.CreateInvoiceAsync(h.InactiveStaffId, createReq, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.CreateInvoiceAsync(h.AdminId, createReq, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.DecideAdjustmentAsync(h.ReceptionistId, Guid.NewGuid(), new DecideBillingAdjustmentRequest(true, "No"), CancellationToken.None));
        Assert.Equal(4, h.Audit.Entries.Count(e => e.Outcome == "denied"));
    }

    [Fact]
    public async Task DailySummaryAggregatesKathmanduDateCorrectly()
    {
        var h = new BillingTestHarness();
        var inv = await h.CreateAndIssueInvoiceAsync(9000m);
        await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "c1", inv.InvoiceId, PaymentMethod.Cash, 3000m), CancellationToken.None);
        var qr = await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "q1", inv.InvoiceId, PaymentMethod.NepalQr, 2000m, "QR-100"), CancellationToken.None);
        await h.Port.ReconcilePendingPaymentAsync(h.ReceptionistId, qr.Data!.PaymentId, new ReconcilePaymentRequest(true, "OK"), CancellationToken.None);
        await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "b1", inv.InvoiceId, PaymentMethod.BankTransfer, 1000m, "BNK-200"), CancellationToken.None);
        var summary = await h.Port.GetDailySummaryAsync(h.ReceptionistId, BillingTestHarness.ClinicDate, CancellationToken.None);
        AssertDailySummary(summary);
    }

    [Fact]
    public async Task ProtectedExportRequiresExportFullAndValidStepUpMfa()
    {
        var h = new BillingTestHarness();
        await h.CreateAndIssueInvoiceAsync(1200m);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.BuildProtectedExportManifestAsync(h.ReceptionistId, "123456", CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.BuildProtectedExportManifestAsync(h.OwnerId, "wrong", CancellationToken.None));
        var manifest = await h.Port.BuildProtectedExportManifestAsync(h.OwnerId, "123456", CancellationToken.None);
        AssertExportManifest(manifest);
    }

    private static async Task VerifyCashAndPendingBankAsync(BillingTestHarness h, Guid invoiceId)
    {
        var cash = await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "h-cash", invoiceId, PaymentMethod.Cash, 3000m), CancellationToken.None);
        Assert.Equal(PaymentStatus.Accepted, cash.Data!.Status);
        var afterCash = await h.Port.GetInvoiceAsync(h.ReceptionistId, invoiceId, CancellationToken.None);
        Assert.Equal(6000m, afterCash!.ConfirmedDueNpr);
        var bank = await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "h-bank", invoiceId, PaymentMethod.BankTransfer, 2000m, "NIC-9981"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, bank.Data!.Status);
        await VerifyPendingDoesNotReduceDueThenReconcileAsync(h, invoiceId, bank.Data.PaymentId);
    }

    private static async Task VerifyPendingDoesNotReduceDueThenReconcileAsync(BillingTestHarness h, Guid invoiceId, Guid bankPaymentId)
    {
        var whilePending = await h.Port.GetReceiptAsync(h.ReceptionistId, invoiceId, CancellationToken.None);
        Assert.True(whilePending!.IsProvisionalOnly);
        Assert.Equal(6000m, whilePending.Invoice.ConfirmedDueNpr);
        Assert.Equal(2000m, whilePending.Invoice.PendingClaimedNpr);
        var reconciled = await h.Port.ReconcilePendingPaymentAsync(h.ReceptionistId, bankPaymentId, new ReconcilePaymentRequest(true, "Bank statement matched"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Accepted, reconciled.Data!.Status);
        var afterReconcile = await h.Port.GetReceiptAsync(h.ReceptionistId, invoiceId, CancellationToken.None);
        Assert.False(afterReconcile!.IsProvisionalOnly);
        Assert.Equal(4000m, afterReconcile.Invoice.ConfirmedDueNpr);
    }

    private static async Task VerifyOverpaymentHoldAsync(BillingTestHarness h, Guid invoiceId)
    {
        var over = await h.Port.RecordPaymentAsync(h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "h-over", invoiceId, PaymentMethod.Cash, 4500m), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, over.Data!.Status);
        Assert.True(over.Data.IsOverpaymentHold);
        var held = await h.Port.GetInvoiceAsync(h.ReceptionistId, invoiceId, CancellationToken.None);
        Assert.True(held!.HasOverpaymentHold);
        Assert.Equal(4000m, held.ConfirmedDueNpr);
        var attemptAccept = await h.Port.ReconcilePendingPaymentAsync(h.ReceptionistId, over.Data.PaymentId, new ReconcilePaymentRequest(true, "Try accept"), CancellationToken.None);
        Assert.Equal("overpayment_requires_review", attemptAccept.Outcome);
    }

    private static async Task VerifyVoidBlockedWhilePaidAsync(BillingTestHarness h, Guid invoiceId)
    {
        var voidReq = await h.Port.RequestAdjustmentAsync(
            h.ReceptionistId, new RequestBillingAdjustmentRequest(Guid.NewGuid(), invoiceId, null, BillingAdjustmentType.VoidInvoice, 0m, "Cancel"), CancellationToken.None);
        var blocked = await h.Port.DecideAdjustmentAsync(h.OwnerId, voidReq.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Try void"), CancellationToken.None);
        Assert.Equal("cannot_void_paid_invoice", blocked.Outcome);
    }

    private static async Task VerifyReversalAndVoidSucceededAsync(BillingTestHarness h, Guid invoiceId, Guid paymentId)
    {
        var revReq = new RequestBillingAdjustmentRequest(Guid.NewGuid(), invoiceId, paymentId, BillingAdjustmentType.Reversal, 2000m, "Wrong entry");
        var rev = await h.Port.RequestAdjustmentAsync(h.ReceptionistId, revReq, CancellationToken.None);
        Assert.Equal("accepted", (await h.Port.DecideAdjustmentAsync(h.OwnerId, rev.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Confirmed"), CancellationToken.None)).Outcome);
        var voidReq = new RequestBillingAdjustmentRequest(Guid.NewGuid(), invoiceId, null, BillingAdjustmentType.VoidInvoice, 0m, "Void now");
        var v = await h.Port.RequestAdjustmentAsync(h.ReceptionistId, voidReq, CancellationToken.None);
        Assert.Equal("accepted", (await h.Port.DecideAdjustmentAsync(h.AdminId, v.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Approved"), CancellationToken.None)).Outcome);
        var inv = await h.Port.GetInvoiceAsync(h.ReceptionistId, invoiceId, CancellationToken.None);
        Assert.Equal(InvoiceStatus.Voided, inv!.Status);
    }

    private static Task<BillingMutationResult<PaymentDto>> RecordCashAsync(
        BillingTestHarness h, Guid invoiceId, Guid opId, string hash, decimal amount) =>
        h.Port.RecordPaymentAsync(
            h.ReceptionistId, new RecordPaymentRequest(Guid.NewGuid(), opId, hash, invoiceId, PaymentMethod.Cash, amount), CancellationToken.None);

    private static void AssertDailySummary(BillingDailySummaryDto summary)
    {
        Assert.Equal(1, summary.IssuedInvoiceCount);
        Assert.Equal(9000m, summary.TotalInvoicedNpr);
        Assert.Equal(3000m, summary.AcceptedCashNpr);
        Assert.Equal(2000m, summary.AcceptedQrOrBankNpr);
        Assert.Equal(1000m, summary.PendingClaimedNpr);
        Assert.Equal(4000m, summary.ConfirmedOutstandingNpr);
    }

    private static void AssertExportManifest(ProtectedExportManifestDto manifest)
    {
        Assert.Equal(3, manifest.Artifacts.Count);
        Assert.All(manifest.Artifacts, a => Assert.Equal(64, a.Sha256Hex.Length));
        Assert.Equal(1, manifest.Artifacts.Single(a => a.ArtifactName == "invoices.json").RecordCount);
        Assert.Contains("password_hashes", manifest.ExcludedSecretClasses);
        Assert.Contains("totp_secrets", manifest.ExcludedSecretClasses);
        Assert.Contains("session_tokens", manifest.ExcludedSecretClasses);
        Assert.Contains("device_credentials", manifest.ExcludedSecretClasses);
        Assert.Contains("signing_keys", manifest.ExcludedSecretClasses);
    }
}
