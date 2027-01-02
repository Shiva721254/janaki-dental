using Janaki.Contracts;

namespace Janaki.Modules.Billing;

internal static class BillingMoneyRules
{
    private static readonly TimeSpan KathmanduOffset = TimeSpan.FromMinutes(345);

    public static decimal RoundNpr(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public static IReadOnlyList<InvoiceLineItemRecord>? TryBuildLines(IReadOnlyList<InvoiceLineItemInput>? inputs)
    {
        if (inputs is null || inputs.Count == 0) return null;
        var built = new List<InvoiceLineItemRecord>(inputs.Count);
        foreach (var line in inputs)
        {
            var item = TryBuildLine(line);
            if (item is null) return null;
            built.Add(item);
        }
        return built;
    }

    public static InvoiceDto BuildInvoiceDto(InvoiceRecord invoice, IReadOnlyList<PaymentRecord> payments)
    {
        var accepted = SumAccepted(payments);
        var pending = RoundNpr(payments.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.AmountNpr));
        var due = Math.Max(0m, RoundNpr(invoice.NetTotalNpr - accepted));
        var hold = payments.Any(p => p.IsOverpaymentHold && p.Status == PaymentStatus.Pending);
        var credit = Math.Max(0m, RoundNpr(accepted - invoice.NetTotalNpr));
        return CreateInvoiceDto(invoice, accepted, pending, due, hold) with { CreditNpr = credit };
    }

    // What the clinic still holds: accepted payments minus their approved reversals.
    public static decimal SumAccepted(IEnumerable<PaymentRecord> payments) =>
        RoundNpr(payments.Where(p => p.Status == PaymentStatus.Accepted).Sum(p => p.AmountNpr - p.ReversedNpr));

    public static decimal ComputeConfirmedDue(InvoiceRecord invoice, IEnumerable<PaymentRecord> payments) =>
        Math.Max(0m, RoundNpr(invoice.NetTotalNpr - SumAccepted(payments)));

    public static PaymentDto ToPaymentDto(PaymentRecord p) =>
        new(p.PaymentId, p.OperationId, p.InvoiceId, p.PatientId, p.Method, p.AmountNpr, p.Status,
            p.IsOverpaymentHold, p.Reference, p.DestinationLabel, p.EvidenceNote,
            p.RecordedByAccountId, p.RecordedUtc, p.ReconciledByAccountId, p.ReconciledUtc)
        {
            ReversedNpr = p.ReversedNpr
        };

    public static BillingAdjustmentDto ToAdjustmentDto(BillingAdjustmentRecord a) =>
        new(a.AdjustmentId, a.InvoiceId, a.TargetPaymentId, a.AdjustmentType, a.AmountNpr, a.Reason,
            a.Status, a.RequestedByAccountId, a.RequestedUtc, a.DecidedByAccountId, a.DecidedUtc, a.DecisionNote);

    public static bool IsValidPaymentMethod(string? method) =>
        method is PaymentMethod.Cash or PaymentMethod.NepalQr or PaymentMethod.BankTransfer;

    public static bool RequiresReference(string method) =>
        method is PaymentMethod.NepalQr or PaymentMethod.BankTransfer;

    public static string BuildReceiptNotice(bool isProvisional) =>
        isProvisional
            ? "PROVISIONAL NON-FISCAL RECEIPT (SYNTHETIC): Not an official IRD tax invoice; subject to issuance or payment reconciliation."
            : "NON-FISCAL CLINIC RECEIPT (SYNTHETIC): Issued for internal clinic record keeping only; not an official IRD tax invoice.";

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) ResolveClinicDayBounds(IClinicClock clock, DateOnly clinicDate)
    {
        var offset = ResolveClinicOffset(clock, clinicDate);
        var start = new DateTimeOffset(clinicDate.ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();
        var end = new DateTimeOffset(clinicDate.AddDays(1).ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();
        return (start, end);
    }

    public static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static InvoiceLineItemRecord? TryBuildLine(InvoiceLineItemInput line)
    {
        if (line.LineId == Guid.Empty || string.IsNullOrWhiteSpace(line.Description)) return null;
        if (line.Quantity <= 0 || line.UnitPriceNpr < 0m) return null;
        var unit = RoundNpr(line.UnitPriceNpr);
        var total = RoundNpr(line.Quantity * unit);
        return new InvoiceLineItemRecord(line.LineId, line.TreatmentId, line.Description.Trim(), line.Quantity, unit, total);
    }

    private static InvoiceDto CreateInvoiceDto(
        InvoiceRecord i, decimal accepted, decimal pending, decimal due, bool hold) =>
        new(i.InvoiceId, i.PatientId, i.VisitId, i.SerialNumber, i.Status, i.Lines,
            i.SubtotalNpr, i.DiscountTotalNpr, i.NetTotalNpr, accepted, pending, due, hold,
            i.Notes, i.CreatedByAccountId, i.CreatedUtc, i.IssuedUtc, i.RowVersion);

    private static TimeSpan ResolveClinicOffset(IClinicClock clock, DateOnly clinicDate)
    {
        if (TryFindTimeZone(clock.ClinicTimeZoneId, out var tz)
            || TryFindTimeZone("Asia/Kathmandu", out tz)
            || TryFindTimeZone("Nepal Standard Time", out tz))
        {
            return tz!.GetUtcOffset(clinicDate.ToDateTime(TimeOnly.MinValue));
        }
        return KathmanduOffset;
    }

    private static bool TryFindTimeZone(string? id, out TimeZoneInfo? tz)
    {
        tz = null;
        return !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out tz);
    }
}
