using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualBasic.FileIO;
using TaxBenefitTracker.Models;

namespace TaxBenefitTracker.Services;

public sealed record CsvPreviewRow(int Line, string Date, string BaseYear,
    string Type, string Subtype, string Amount, string Result);

public sealed record CsvImportPreview(IReadOnlyList<CsvPreviewRow> Rows,
    IReadOnlyList<PaymentRecord> ValidPayments, int Duplicates, int Invalid);

public static class PaymentCsvService
{
    public const int MaximumRows = 10000;
    public const int MaximumBytes = 10 * 1024 * 1024;
    private static readonly string[] Headers = {
        "received_date", "base_year", "payment_type", "payment_subtype", "description", "amount"
    };

    public static CsvImportPreview Preview(TextReader reader, long userId,
        IEnumerable<PaymentRecord> existing, DateOnly today)
    {
        if (userId <= 0) throw new ArgumentException("Authentication is required.");
        using var parser = new TextFieldParser(reader)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");
        string[] header = parser.ReadFields() ?? Array.Empty<string>();
        if (header.Length != Headers.Length ||
            !header.Select((h, i) => h.Trim().TrimStart('\uFEFF')
                .Equals(Headers[i], StringComparison.OrdinalIgnoreCase)).All(x => x))
            throw new FormatException("CSV must have the six payment columns in the required order.");

        var seen = new HashSet<PaymentDuplicateKey>(existing.Where(p => p.UserId == userId)
            .Select(PaymentDuplicateKey.From));
        var rows = new List<CsvPreviewRow>();
        var valid = new List<PaymentRecord>();
        int duplicates = 0, invalid = 0;
        while (!parser.EndOfData)
        {
            if (rows.Count >= MaximumRows)
                throw new FormatException("Import at most 10,000 records at a time.");
            int line = (int)parser.LineNumber;
            string[] fields;
            try
            {
                fields = parser.ReadFields() ?? Array.Empty<string>();
            }
            catch (MalformedLineException)
            {
                // Do not attempt recovery across ambiguous quoted newlines.
                throw new FormatException($"Invalid CSV quoting near line {line}. No records were imported.");
            }
            string Field(int i) => i < fields.Length ? fields[i] : string.Empty;
            string received = Field(0).Trim(), baseYear = Field(1).Trim(),
                type = Field(2).Trim(), subtype = UnescapeSpreadsheetText(Field(3)).Trim(),
                description = UnescapeSpreadsheetText(Field(4)), amount = Field(5).Trim();
            string result;
            if (fields.Length != Headers.Length)
                result = "Invalid: expected 6 fields";
            else if (!DateOnly.TryParseExact(received, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date > today || date == default)
                result = "Invalid: received date";
            else if (!int.TryParse(baseYear, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
                year < 1867 || year > 2200)
                result = "Invalid: base year";
            else if (!PaymentRecord.IsValidPaymentType(type))
                result = "Invalid: choose Benefit or Refund";
            else if (string.IsNullOrWhiteSpace(subtype))
                result = "Invalid: missing subtype";
            else if (!decimal.TryParse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value) ||
                value != decimal.Round(value, 2) || value < long.MinValue / 100m || value > long.MaxValue / 100m)
                result = "Invalid: amount";
            else
            {
                var record = new PaymentRecord {
                    UserId = userId, ReceivedDate = date, BaseYear = year,
                    PaymentType = type, PaymentSubtype = subtype,
                    Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                    Amount = value
                };
                if (!seen.Add(PaymentDuplicateKey.From(record)))
                {
                    duplicates++;
                    result = "Duplicate (skipped)";
                }
                else
                {
                    valid.Add(record);
                    result = "Ready";
                }
            }
            if (result.StartsWith("Invalid:", StringComparison.Ordinal)) invalid++;
            rows.Add(new CsvPreviewRow(line, received, baseYear, type, subtype, amount, result));
        }
        return new CsvImportPreview(rows, valid, duplicates, invalid);
    }

    public static void Write(TextWriter writer, IEnumerable<PaymentRecord> records)
    {
        writer.WriteLine(string.Join(",", Headers));
        foreach (var record in records)
        {
            writer.WriteLine(string.Join(",", new[] {
                record.ReceivedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                record.BaseYear.ToString(CultureInfo.InvariantCulture), Quote(record.PaymentType),
                Quote(EscapeSpreadsheetText(record.PaymentSubtype)),
                Quote(EscapeSpreadsheetText(record.Description ?? string.Empty)),
                record.Amount.ToString("0.00", CultureInfo.InvariantCulture)
            }));
        }
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    // Avoid executable spreadsheet formulas. Prefix dangerous text and literal
    // leading apostrophes; the matching import convention reverses this escape.
    private static bool NeedsEscape(string text)
    {
        if (text.StartsWith("'", StringComparison.Ordinal)) return true;
        string trimmed = text.TrimStart();
        return text.StartsWith("\t", StringComparison.Ordinal) ||
            text.StartsWith("\r", StringComparison.Ordinal) ||
            text.StartsWith("\n", StringComparison.Ordinal) ||
            (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]));
    }

    private static string EscapeSpreadsheetText(string value) =>
        NeedsEscape(value) ? "'" + value : value;

    private static string UnescapeSpreadsheetText(string value) =>
        value.StartsWith("'", StringComparison.Ordinal) && NeedsEscape(value[1..])
            ? value[1..] : value;
}
