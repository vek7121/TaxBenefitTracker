using System;

namespace TaxBenefitTracker.Models;

public class PaymentRecord
{
    public const string Benefit = "Benefit";
    public const string Refund = "Refund";
    public const string Unclassified = "Unclassified";

    public static bool IsValidPaymentType(string? value) =>
        value is Benefit or Refund;

    public long RecordId { get; set; }

    public long UserId { get; set; }

    public DateOnly ReceivedDate { get; set; }

    public int BaseYear { get; set; }

    public string PaymentType { get; set; } = string.Empty;

    public string PaymentSubtype { get; set; } = string.Empty;

    public string? Description { get; set; }

    public decimal Amount { get; set; }
}
