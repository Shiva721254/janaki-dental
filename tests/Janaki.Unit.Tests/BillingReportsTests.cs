using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class BillingReportsTests
{
    [Fact]
    public async Task DateRangeReportAggregatesPaymentsDiscountsAndPendingClaims()
    {
        var h = new BillingTestHarness();
        await SeedRangeScenarioAsync(h);
        var from = BillingTestHarness.ClinicDate;
        var report = await h.Port.GetDateRangeReportAsync(h.ReceptionistId, from, from, CancellationToken.None);
        AssertRangeTotals(report);
        Assert.Contains(h.Audit.Entries, e => e.Action == "billing.report.range" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task DateRangeReportRejectsInvertedAndOverlongRanges()
    {
        var h = new BillingTestHarness();
        var start = BillingTestHarness.ClinicDate;
        var inverted = await Assert.ThrowsAsync<ArgumentException>(
            () => h.Port.GetDateRangeReportAsync(h.ReceptionistId, start.AddDays(1), start, CancellationToken.None));
        var overlong = await Assert.ThrowsAsync<ArgumentException>(
            () => h.Port.GetDateRangeReportAsync(h.ReceptionistId, start, start.AddDays(367), CancellationToken.None));
        var maxValid = await h.Port.GetDateRangeReportAsync(h.ReceptionistId, start, start.AddDays(366), CancellationToken.None);
        Assert.Equal("invalid_date_range", inverted.Message);
        Assert.Equal("invalid_date_range", overlong.Message);
        Assert.Equal(0, maxValid.IssuedInvoiceCount);
    }

    [Fact]
    public async Task PatientStatementSummarizesIssuedInvoicesAndExcludesDraftAndVoided()
    {
        var h = new BillingTestHarness();
        await SeedStatementScenarioAsync(h);
        var statement = await h.Port.GetPatientStatementAsync(h.ReceptionistId, h.PatientId, CancellationToken.None);
        AssertStatementTotals(h.PatientId, statement);
        Assert.Contains(h.Audit.Entries, e => e.Action == "billing.statement.read" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task ReportsAndStatementsDenyUnauthorizedAndInactiveActors()
    {
        var h = new BillingTestHarness();
        var day = BillingTestHarness.ClinicDate;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetDateRangeReportAsync(h.DentistId, day, day, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetDateRangeReportAsync(h.AdminId, day, day, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetDateRangeReportAsync(h.InactiveStaffId, day, day, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetPatientStatementAsync(h.DentistId, h.PatientId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetPatientStatementAsync(h.AdminId, h.PatientId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Port.GetPatientStatementAsync(h.InactiveStaffId, h.PatientId, CancellationToken.None));
        Assert.True(h.Audit.Entries.Count(e => e.Outcome == "denied") >= 6);
    }

    private static async Task SeedRangeScenarioAsync(BillingTestHarness h)
    {
        var inv1 = await h.CreateAndIssueInvoiceAsync(10000m);
        await ApplyDiscountAsync(h, inv1.InvoiceId, 1000m);
        await RecordPaymentAsync(h, inv1.InvoiceId, PaymentMethod.Cash, 2000m, null, false);
        await RecordPaymentAsync(h, inv1.InvoiceId, PaymentMethod.NepalQr, 1500m, "QR-001", true);
        await RecordPaymentAsync(h, inv1.InvoiceId, PaymentMethod.BankTransfer, 2500m, "BANK-001", true);
        await RecordPaymentAsync(h, inv1.InvoiceId, PaymentMethod.NepalQr, 800m, "QR-PEND", false);
        await CreateDraftInvoiceAsync(h, 5000m);
    }

    private static void AssertRangeTotals(BillingRangeReportDto report)
    {
        Assert.Equal(1, report.IssuedInvoiceCount);
        Assert.Equal(9000m, report.TotalInvoicedNpr);
        Assert.Equal(1000m, report.TotalDiscountsNpr);
        Assert.Equal(2000m, report.AcceptedCashNpr);
        Assert.Equal(1500m, report.AcceptedNepalQrNpr);
        Assert.Equal(2500m, report.AcceptedBankTransferNpr);
        Assert.Equal(800m, report.PendingClaimedNpr);
        Assert.Equal(3000m, report.ConfirmedOutstandingNpr);
    }

    private static async Task SeedStatementScenarioAsync(BillingTestHarness h)
    {
        var issued = await h.CreateAndIssueInvoiceAsync(6000m);
        await RecordPaymentAsync(h, issued.InvoiceId, PaymentMethod.Cash, 2500m, null, false);
        await RecordPaymentAsync(h, issued.InvoiceId, PaymentMethod.BankTransfer, 1000m, "BANK-PEND", false);
        var toVoid = await h.CreateAndIssueInvoiceAsync(3000m);
        await VoidInvoiceAsync(h, toVoid.InvoiceId);
        await CreateDraftInvoiceAsync(h, 1500m);
    }

    private static void AssertStatementTotals(Guid patientId, PatientStatementDto statement)
    {
        Assert.Equal(patientId, statement.PatientId);
        Assert.Equal(3, statement.Invoices.Count);
        Assert.Equal(6000m, statement.TotalBilledNpr);
        Assert.Equal(2500m, statement.TotalAcceptedPaidNpr);
        Assert.Equal(1000m, statement.TotalPendingClaimedNpr);
        Assert.Equal(3500m, statement.TotalConfirmedDueNpr);
        Assert.Contains("NON-FISCAL", statement.Notice, StringComparison.Ordinal);
        Assert.Contains("SYNTHETIC", statement.Notice, StringComparison.Ordinal);
    }

    private static async Task ApplyDiscountAsync(BillingTestHarness h, Guid invoiceId, decimal amountNpr)
    {
        var req = new RequestBillingAdjustmentRequest(
            Guid.NewGuid(), invoiceId, null, BillingAdjustmentType.Discount, amountNpr, "Synthetic discount");
        var created = await h.Port.RequestAdjustmentAsync(h.ReceptionistId, req, CancellationToken.None);
        await h.Port.DecideAdjustmentAsync(
            h.OwnerId, created.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Approved"), CancellationToken.None);
    }

    private static async Task VoidInvoiceAsync(BillingTestHarness h, Guid invoiceId)
    {
        var req = new RequestBillingAdjustmentRequest(
            Guid.NewGuid(), invoiceId, null, BillingAdjustmentType.VoidInvoice, 0m, "Synthetic void");
        var created = await h.Port.RequestAdjustmentAsync(h.ReceptionistId, req, CancellationToken.None);
        await h.Port.DecideAdjustmentAsync(
            h.OwnerId, created.Data!.AdjustmentId, new DecideBillingAdjustmentRequest(true, "Voided"), CancellationToken.None);
    }

    private static async Task RecordPaymentAsync(
        BillingTestHarness h, Guid invoiceId, string method, decimal amountNpr, string? reference, bool reconcileAccept)
    {
        var req = new RecordPaymentRequest(
            Guid.NewGuid(), Guid.NewGuid(), $"hash-{Guid.NewGuid():N}", invoiceId, method, amountNpr, reference);
        var recorded = await h.Port.RecordPaymentAsync(h.ReceptionistId, req, CancellationToken.None);
        if (reconcileAccept)
        {
            await h.Port.ReconcilePendingPaymentAsync(
                h.ReceptionistId, recorded.Data!.PaymentId, new ReconcilePaymentRequest(true, "Confirmed"), CancellationToken.None);
        }
    }

    private static Task<BillingMutationResult<InvoiceDto>> CreateDraftInvoiceAsync(BillingTestHarness h, decimal unitPriceNpr)
    {
        var line = new InvoiceLineItemInput(Guid.NewGuid(), null, "Synthetic Draft", 1, unitPriceNpr);
        return h.Port.CreateInvoiceAsync(
            h.ReceptionistId, new CreateInvoiceRequest(Guid.NewGuid(), h.PatientId, null, [line]), CancellationToken.None);
    }
}
