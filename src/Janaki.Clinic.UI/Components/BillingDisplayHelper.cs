using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal static class BillingDisplayHelper
{
    internal static readonly string[] PaymentMethods =
    [
        PaymentMethod.Cash,
        PaymentMethod.NepalQr,
        PaymentMethod.BankTransfer
    ];

    internal static readonly string[] AdjustmentTypes =
    [
        BillingAdjustmentType.Discount,
        BillingAdjustmentType.Reversal,
        BillingAdjustmentType.VoidInvoice
    ];

    internal static string FormatNpr(decimal amount) =>
        $"NPR {amount.ToString("N2", CultureInfo.InvariantCulture)}";

    internal static string MethodLabel(string method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.NepalQr => "Nepal QR",
        PaymentMethod.BankTransfer => "Bank Transfer",
        _ => method
    };

    internal static string PaymentStatusLabel(string status) => status switch
    {
        PaymentStatus.Pending => "Pending (Unreconciled)",
        PaymentStatus.Accepted => "Accepted",
        PaymentStatus.Rejected => "Rejected",
        PaymentStatus.Reversed => "Reversed",
        _ => status
    };

    internal static string AdjustmentTypeLabel(string type) => type switch
    {
        BillingAdjustmentType.Discount => "Discount",
        BillingAdjustmentType.Reversal => "Payment Reversal",
        BillingAdjustmentType.VoidInvoice => "Void Invoice",
        _ => type
    };

    internal static string AdjustmentStatusLabel(string status) => status switch
    {
        BillingAdjustmentStatus.PendingApproval => "Pending Approval",
        BillingAdjustmentStatus.Approved => "Approved",
        BillingAdjustmentStatus.Rejected => "Rejected",
        _ => status
    };

    internal static string ComputePaymentPayloadHash(Guid invoiceId, string method, decimal amountNpr, string? reference)
    {
        var raw = $"{invoiceId:N}|{method}|{amountNpr.ToString("F2", CultureInfo.InvariantCulture)}|{reference?.Trim() ?? string.Empty}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    internal static string ShortId(Guid id) => id.ToString("N")[..8];
}
