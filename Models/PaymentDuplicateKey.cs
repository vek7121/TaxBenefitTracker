using System;

namespace TaxBenefitTracker.Models;

// Used for CSV preview and the transaction-time duplicate recheck.
public readonly record struct PaymentDuplicateKey(
    DateOnly ReceivedDate, int BaseYear, string Type, string Subtype, decimal Amount)
{
    public static PaymentDuplicateKey From(PaymentRecord record) =>
        new(record.ReceivedDate, record.BaseYear, record.PaymentType,
            record.PaymentSubtype.Trim().ToUpperInvariant(), record.Amount);
}
