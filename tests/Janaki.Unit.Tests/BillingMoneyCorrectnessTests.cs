using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class BillingMoneyCorrectnessTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task DiscountAfterFullPaymentShowsMoneyOwedToPatient()
    {
        var h = new BillingTestHarness();
        var invoice = await h.CreateAndIssueInvoiceAsync(2000m);
        await PayCashAsync(h, invoice.InvoiceId, 2000m);
        await AdjustAsync(h, new(Guid.NewGuid(), invoice.InvoiceId, null, BillingAdjustmentType.Discount, 500m, "Courtesy"));
        var saved = await h.Port.GetInvoiceAsync(h.ReceptionistId, invoice.InvoiceId, None);
        Assert.Equal((0m, 500m), (saved!.ConfirmedDueNpr, saved.CreditNpr));
        Assert.Equal(500m, (await h.Port.GetPatientStatementAsync(h.ReceptionistId, h.PatientId, None)).TotalCreditNpr);
    }

    [Fact]
    public async Task PartialReversalKeepsTheRestOfThePayment()
    {
        var h = new BillingTestHarness();
        var invoice = await h.CreateAndIssueInvoiceAsync(2000m);
        var payment = await PayCashAsync(h, invoice.InvoiceId, 2000m);
        Assert.Equal("accepted", await ReverseAsync(h, payment, 500m));
        var saved = await h.Port.GetInvoiceAsync(h.ReceptionistId, invoice.InvoiceId, None);
        Assert.Equal((1500m, 500m), (saved!.AcceptedPaidNpr, saved.ConfirmedDueNpr));
        var day = await h.Port.GetDailySummaryAsync(h.ReceptionistId, BillingTestHarness.ClinicDate, None);
        Assert.Equal(1500m, day.AcceptedCashNpr);
    }

    [Fact]
    public async Task ReversalsCannotExceedThePayment()
    {
        var h = new BillingTestHarness();
        var invoice = await h.CreateAndIssueInvoiceAsync(2000m);
        var payment = await PayCashAsync(h, invoice.InvoiceId, 2000m);
        var early = Reversal(payment, 1500m);
        await h.Port.RequestAdjustmentAsync(h.ReceptionistId, early, None);
        Assert.Equal("accepted", await ReverseAsync(h, payment, 800m));
        Assert.Equal("invalid_amount", (await h.Port.DecideAdjustmentAsync(h.OwnerId, early.AdjustmentId, new(true, "Late"), None)).Outcome);
        Assert.Equal("invalid_amount", (await h.Port.RequestAdjustmentAsync(h.ReceptionistId, Reversal(payment, 1201m), None)).Outcome);
    }

    [Fact]
    public async Task CashReceivedLaterIsReportedOnTheLaterDay()
    {
        var h = new BillingTestHarness();
        var invoice = await h.CreateAndIssueInvoiceAsync(2000m);
        h.Clock.UtcNow = BillingTestHarness.FixedUtc.AddDays(3);
        await PayCashAsync(h, invoice.InvoiceId, 2000m);
        var (issued, paid) = (BillingTestHarness.ClinicDate, BillingTestHarness.ClinicDate.AddDays(3));
        Assert.Equal(0m, (await h.Port.GetDailySummaryAsync(h.ReceptionistId, issued, None)).AcceptedCashNpr);
        Assert.Equal(2000m, (await h.Port.GetDailySummaryAsync(h.ReceptionistId, paid, None)).AcceptedCashNpr);
        Assert.Equal(2000m, (await h.Port.GetDateRangeReportAsync(h.ReceptionistId, issued, paid, None)).AcceptedCashNpr);
    }

    [Fact]
    public async Task ChangedAmountIsRefusedEvenWithTheSameHash()
    {
        var h = new BillingTestHarness();
        var invoice = await h.CreateAndIssueInvoiceAsync(2000m);
        var request = new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "same-hash", invoice.InvoiceId, PaymentMethod.Cash, 100m);
        Assert.Equal("accepted", (await h.Port.RecordPaymentAsync(h.ReceptionistId, request, None)).Outcome);
        var changed = await h.Port.RecordPaymentAsync(h.ReceptionistId, request with { AmountNpr = 900m }, None);
        Assert.Equal("payload_hash_mismatch", changed.Outcome);
    }

    private static async Task<PaymentDto> PayCashAsync(BillingTestHarness h, Guid invoiceId, decimal amount)
    {
        var request = new RecordPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), "hash", invoiceId, PaymentMethod.Cash, amount);
        return (await h.Port.RecordPaymentAsync(h.ReceptionistId, request, None)).Data!;
    }

    private static Task<string> ReverseAsync(BillingTestHarness h, PaymentDto payment, decimal amount) =>
        AdjustAsync(h, Reversal(payment, amount));

    private static RequestBillingAdjustmentRequest Reversal(PaymentDto payment, decimal amount) =>
        new(Guid.NewGuid(), payment.InvoiceId, payment.PaymentId, BillingAdjustmentType.Reversal, amount, "Returned to patient");

    private static async Task<string> AdjustAsync(BillingTestHarness h, RequestBillingAdjustmentRequest request)
    {
        await h.Port.RequestAdjustmentAsync(h.ReceptionistId, request, None);
        return (await h.Port.DecideAdjustmentAsync(h.OwnerId, request.AdjustmentId, new(true, "Checked"), None)).Outcome;
    }
}
