
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.Repositories;

public class PaymentRepository
{
    private readonly DatabaseService _databaseService;

    public PaymentRepository(DatabaseService databaseService)
    {
        _databaseService = databaseService;
    }

    // CREATE - Add a payment record
    public long AddPayment(PaymentRecord payment)
    {
        ValidatePayment(payment);

        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            INSERT INTO PaymentRecord (
                user_id,
                received_date,
                base_year,
                payment_type,
                payment_subtype,
                description,
                amount
            )
            VALUES (
                $userId,
                $receivedDate,
                $baseYear,
                $paymentType,
                $paymentSubtype,
                $description,
                $amount
            )
            RETURNING record_id;
        ";

        AddParameters(command, payment);

        return Convert.ToInt64(command.ExecuteScalar());
    }

    // READ - Retrieve all payments belonging to a user
    public List<PaymentRecord> GetPaymentsByUser(long userId)
    {
        var payments = new List<PaymentRecord>();

        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                record_id,
                user_id,
                received_date,
                base_year,
                payment_type,
                payment_subtype,
                description,
                amount
            FROM PaymentRecord
            WHERE user_id = $userId
            ORDER BY received_date DESC, record_id DESC;
        ";

        command.Parameters.AddWithValue("$userId", userId);

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            payments.Add(ReadPayment(reader));
        }

        return payments;
    }

    // Import all accepted rows in one transaction. Recheck the duplicates
    // against the live database, so a stale preview cannot insert duplicates.
    public int ImportUniquePayments(long userId, IReadOnlyList<PaymentRecord> records)
    {
        if (userId <= 0) throw new ArgumentException("Invalid profile.");
        foreach (var payment in records)
        {
            if (payment.UserId != userId)
                throw new ArgumentException("Payment belongs to another profile.");
            ValidatePayment(payment);
            if (payment.ReceivedDate > DateOnly.FromDateTime(DateTime.Today))
                throw new ArgumentException("Received date cannot be in the future.");
        }
        using var connection = _databaseService.GetConnection();
        using var transaction = connection.BeginTransaction();
        var seen = new HashSet<PaymentDuplicateKey>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = @"SELECT record_id,user_id,received_date,base_year,
                payment_type,payment_subtype,description,amount FROM PaymentRecord
                WHERE user_id=$userId;";
            select.Parameters.AddWithValue("$userId", userId);
            using var reader = select.ExecuteReader();
            while (reader.Read()) seen.Add(PaymentDuplicateKey.From(ReadPayment(reader)));
        }
        int inserted = 0;
        foreach (var payment in records)
        {
            if (!seen.Add(PaymentDuplicateKey.From(payment))) continue;
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = @"INSERT INTO PaymentRecord
                (user_id,received_date,base_year,payment_type,payment_subtype,description,amount)
                VALUES ($userId,$receivedDate,$baseYear,$paymentType,$paymentSubtype,$description,$amount);";
            AddParameters(insert, payment);
            insert.ExecuteNonQuery();
            inserted++;
        }
        transaction.Commit();
        return inserted;
    }

    // READ - Retrieve a specific payment
    public PaymentRecord? GetPaymentById(
        long recordId, long userId)
    {
        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                record_id,
                user_id,
                received_date,
                base_year,
                payment_type,
                payment_subtype,
                description,
                amount
            FROM PaymentRecord
            WHERE record_id = $recordId
            AND user_id = $userId;
        ";

        command.Parameters.AddWithValue("$recordId", recordId);
        command.Parameters.AddWithValue("$userId", userId);

        using var reader = command.ExecuteReader();

        if (reader.Read())
        {
            return ReadPayment(reader);
        }

        return null;
    }

    // Possible duplicates are a warning, not a uniqueness constraint.
    // Compare the current user's six matching fields, excluding the edited row.
    public List<PaymentRecord> FindDuplicatePayments(PaymentRecord payment)
    {
        ValidatePayment(payment);

        var matches = new List<PaymentRecord>();
        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT record_id, user_id, received_date, base_year,
                   payment_type, payment_subtype, description, amount
            FROM PaymentRecord
            WHERE user_id = $userId
              AND record_id <> $recordId
              AND received_date = $receivedDate
              AND base_year = $baseYear
              AND payment_type = $paymentType
              AND amount = $amount
            ORDER BY record_id DESC;";
        command.Parameters.AddWithValue("$userId", payment.UserId);
        command.Parameters.AddWithValue("$recordId", payment.RecordId);
        command.Parameters.AddWithValue("$receivedDate", payment.ReceivedDate.ToString(
            "yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$baseYear", payment.BaseYear);
        command.Parameters.AddWithValue("$paymentType", payment.PaymentType);
        command.Parameters.AddWithValue("$amount", Convert.ToInt64(payment.Amount * 100m));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var existing = ReadPayment(reader);
            // Use .NET's case-insensitive comparison for Unicode too; SQLite
            // NOCASE alone is limited to ASCII. Descriptions are not compared.
            if (string.Equals(existing.PaymentSubtype.Trim(), payment.PaymentSubtype.Trim(),
                StringComparison.OrdinalIgnoreCase))
                matches.Add(existing);
        }
        return matches;
    }

    // UPDATE - Modify an existing payment
    public bool UpdatePayment(PaymentRecord payment)
    {
        ValidatePayment(payment);

        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            UPDATE PaymentRecord
            SET received_date = $receivedDate,
                base_year = $baseYear,
                payment_type = $paymentType,
                payment_subtype = $paymentSubtype,
                description = $description,
                amount = $amount
            WHERE record_id = $recordId
            AND user_id = $userId;
        ";

        AddParameters(command, payment);

        command.Parameters.AddWithValue(
            "$recordId", payment.RecordId);

        return command.ExecuteNonQuery() > 0;
    }

    // DELETE - Remove a payment
    public bool DeletePayment(long recordId, long userId)
    {
        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            DELETE FROM PaymentRecord
            WHERE record_id = $recordId
            AND user_id = $userId;
        ";

        command.Parameters.AddWithValue("$recordId", recordId);
        command.Parameters.AddWithValue("$userId", userId);

        return command.ExecuteNonQuery() > 0;
    }

    // Retrieve payments by base year
    public List<PaymentRecord> GetPaymentsByBaseYear(
        long userId, int baseYear)
    {
        var payments = new List<PaymentRecord>();

        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                record_id,
                user_id,
                received_date,
                base_year,
                payment_type,
                payment_subtype,
                description,
                amount
            FROM PaymentRecord
            WHERE user_id = $userId
            AND base_year = $baseYear
            ORDER BY received_date DESC, record_id DESC;
        ";

        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$baseYear", baseYear);

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            payments.Add(ReadPayment(reader));
        }

        return payments;
    }

    // Retrieve previously entered payment types
    public List<string> GetPaymentTypes(long userId)
    {
        var paymentTypes = new List<string>();

        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT DISTINCT payment_type
            FROM PaymentRecord
            WHERE user_id = $userId
            ORDER BY payment_type;
        ";

        command.Parameters.AddWithValue("$userId", userId);

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            paymentTypes.Add(reader.GetString(0));
        }

        return paymentTypes;
    }

    // Retrieve user-defined subtypes, optionally limited to a category.
    public List<string> GetPaymentSubtypes(long userId, string? paymentType = null)
    {
        var subtypes = new List<string>();
        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT DISTINCT payment_subtype COLLATE NOCASE
            FROM PaymentRecord
            WHERE user_id = $userId
            AND ($paymentType IS NULL OR payment_type = $paymentType)
            ORDER BY payment_subtype COLLATE NOCASE;
        ";
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$paymentType",
            (object?)paymentType ?? DBNull.Value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            subtypes.Add(reader.GetString(0));
        return subtypes;
    }

    // Calculate total payments received
    public decimal GetTotalAmount(long userId)
    {
        using var connection = _databaseService.GetConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT COALESCE(SUM(amount), 0)
            FROM PaymentRecord
            WHERE user_id = $userId;
        ";

        command.Parameters.AddWithValue("$userId", userId);

        return Convert.ToInt64(command.ExecuteScalar()) / 100m;
    }

    // Convert database row into a PaymentRecord object
    private static PaymentRecord ReadPayment(SqliteDataReader reader)
    {
        return new PaymentRecord
        {
            RecordId = reader.GetInt64(0),
            UserId = reader.GetInt64(1),

            ReceivedDate = DateOnly.ParseExact(
                reader.GetString(2),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture),

            BaseYear = reader.GetInt32(3),
            PaymentType = reader.GetString(4),
            PaymentSubtype = reader.GetString(5),

            Description = reader.IsDBNull(6)
                ? null
                : reader.GetString(6),

            Amount = reader.GetInt64(7) / 100m
        };
    }

    // Add SQL parameters
    private static void AddParameters(
        SqliteCommand command, PaymentRecord payment)
    {
        command.Parameters.AddWithValue(
            "$userId", payment.UserId);

        command.Parameters.AddWithValue(
            "$receivedDate",
            payment.ReceivedDate.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture));

        command.Parameters.AddWithValue(
            "$baseYear", payment.BaseYear);

        command.Parameters.AddWithValue(
            "$paymentType", payment.PaymentType.Trim());

        command.Parameters.AddWithValue(
            "$paymentSubtype", payment.PaymentSubtype.Trim());

        command.Parameters.AddWithValue(
            "$description",
            string.IsNullOrWhiteSpace(payment.Description)
                ? (object)DBNull.Value
                : payment.Description.Trim());

        command.Parameters.AddWithValue(
            "$amount", Convert.ToInt64(payment.Amount * 100m));
    }

    // Validate payment before inserting or updating
    private static void ValidatePayment(PaymentRecord payment)
    {
        ArgumentNullException.ThrowIfNull(payment);

        if (payment.UserId <= 0)
        {
            throw new ArgumentException("Invalid user ID.");
        }

        if (payment.ReceivedDate == default)
        {
            throw new ArgumentException("Invalid received date.");
        }

        if (payment.BaseYear < 1867 || payment.BaseYear > 2200)
        {
            throw new ArgumentException(
                "Base year must be between 1867 and 2200.");
        }

        if (!PaymentRecord.IsValidPaymentType(payment.PaymentType))
        {
            throw new ArgumentException(
                "Payment type must be Benefit or Refund.");
        }

        if (string.IsNullOrWhiteSpace(payment.PaymentSubtype))
            throw new ArgumentException("Payment subtype cannot be empty.");

        if (payment.Amount != decimal.Round(payment.Amount, 2))
        {
            throw new ArgumentException(
                "Amount cannot contain more than two decimal places.");
        }

        if (payment.Amount < long.MinValue / 100m ||
            payment.Amount > long.MaxValue / 100m)
        {
            throw new ArgumentException("Amount is out of range.");
        }
    }
}
