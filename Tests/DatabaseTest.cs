
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Repositories;
using TaxBenefitTracker.Services;
using TaxBenefitTracker.ViewModels;

namespace TaxBenefitTracker.Tests;

public static class DatabaseTest
{
    public static void Run(DatabaseService databaseService)
    {
        var userRepository =
            new UserRepository(databaseService);

        var paymentRepository =
            new PaymentRepository(databaseService);

        long userId = 0;
        long paymentId = 0;

        Console.WriteLine("=== DATABASE TEST STARTED ===");

        try
        {
            // Test 1: Create user
            userId = userRepository.AddUser(
                "TestUser_" + Guid.NewGuid().ToString("N"),
                "Test",
                "User",
                new DateOnly(2000, 1, 1),
                "583729");

            Require(userId > 0, "Create user");

            // Test 2: Retrieve user
            var user = userRepository.GetUserById(userId);

            Require(user != null, "Retrieve user");

            // Test 3: Update user
            user!.Username = "Updated_" +
                Guid.NewGuid().ToString("N");

            Require(
                userRepository.UpdateUser(user),
                "Update user");

            // Test 4: Create payment
            var payment = new PaymentRecord
            {
                UserId = userId,
                ReceivedDate = new DateOnly(2026, 4, 15),
                BaseYear = 2025,
                PaymentType = PaymentRecord.Refund,
                PaymentSubtype = "Income Tax Refund",
                Description = "Test payment",
                Amount = 1250.50m
            };

            paymentId = paymentRepository.AddPayment(payment);

            Require(paymentId > 0, "Create payment");

            // Test 5: Retrieve payment
            var savedPayment =
                paymentRepository.GetPaymentById(
                    paymentId, userId);

            Require(
                savedPayment != null &&
                savedPayment.Amount == 1250.50m &&
                savedPayment.PaymentType == PaymentRecord.Refund &&
                savedPayment.PaymentSubtype == "Income Tax Refund" &&
                savedPayment.BaseYear == 2025 &&
                savedPayment.ReceivedDate ==
                    new DateOnly(2026, 4, 15),
                "Retrieve payment");

            // Test 6: Update payment
            savedPayment!.Amount = 1500.75m;
            savedPayment.PaymentSubtype = "Reassessment Refund";

            Require(
                paymentRepository.UpdatePayment(savedPayment),
                "Update payment");

            Require(paymentRepository.GetPaymentById(paymentId, userId)?.PaymentSubtype ==
                "Reassessment Refund", "Updated subtype persists");

            // Test 7: Calculate total
            decimal total =
                paymentRepository.GetTotalAmount(userId);

            Require(
                total == 1500.75m,
                "Calculate total");

            // Test 8: Filter by base year
            var payments =
                paymentRepository.GetPaymentsByBaseYear(
                    userId, 2025);

            Require(
                payments.Count == 1,
                "Filter by base year");

            // Test 9: Retrieve payment types
            var types =
                paymentRepository.GetPaymentTypes(userId);

            Require(
                types.SequenceEqual(new[] { PaymentRecord.Refund }),
                "Retrieve payment types");

            Require(paymentRepository.GetPaymentSubtypes(userId, PaymentRecord.Refund)
                .SequenceEqual(new[] { "Reassessment Refund" }), "Retrieve refund subtypes");

            var benefit = new PaymentRecord
            {
                UserId = userId,
                ReceivedDate = new DateOnly(2026, 4, 15),
                BaseYear = 2025,
                PaymentType = PaymentRecord.Benefit,
                PaymentSubtype = "OTB",
                Amount = 25.25m
            };
            long benefitId = paymentRepository.AddPayment(benefit);
            Require(paymentRepository.GetPaymentSubtypes(userId, PaymentRecord.Benefit)
                .SequenceEqual(new[] { "OTB" }) &&
                paymentRepository.GetPaymentSubtypes(userId).Count == 2,
                "Subtypes are scoped to their payment category");

            benefit.PaymentType = PaymentRecord.Unclassified;
            RequireThrows<ArgumentException>(() => paymentRepository.AddPayment(benefit),
                "Reject unclassified new payment");
            benefit.PaymentType = PaymentRecord.Benefit;
            benefit.PaymentSubtype = " ";
            RequireThrows<ArgumentException>(() => paymentRepository.AddPayment(benefit),
                "Reject blank subtype");

            var session = new SessionService();
            session.StartSession(userRepository.GetUserById(userId)!);
            var dashboard = new DashboardViewModel(session.CurrentUser!, userRepository,
                paymentRepository, session, () => { }, () => { }, _ => { });
            Require(dashboard.LifetimeBenefitTotal == Currency(25.25m) &&
                dashboard.LifetimeRefundTotal == Currency(1500.75m) &&
                dashboard.LifetimeTotal == Currency(1526m), "Dashboard classification totals");
            dashboard.SelectedPaymentType = dashboard.PaymentTypeOptions.Single(
                t => t.Value == PaymentRecord.Benefit);
            Require(dashboard.FilteredPayments.Count == 1 &&
                dashboard.FilteredPayments[0].RecordId == benefitId &&
                dashboard.PaymentSubtypeOptions.All(t => t.Value != "Reassessment Refund"),
                "Filter by payment type and scope subtype options");
            dashboard.SelectedPaymentSubtype = dashboard.PaymentSubtypeOptions.Single(t => t.Value == "OTB");
            dashboard.SelectedPaymentType = dashboard.PaymentTypeOptions.Single(t => t.Value == PaymentRecord.Refund);
            Require(dashboard.SelectedPaymentSubtype?.Value == null && dashboard.FilteredRecordCount == 1,
                "Changing category clears incompatible subtype filter");
            dashboard.ClearFiltersCommand.Execute(null);
            dashboard.SearchText = "reassessment";
            Require(dashboard.FilteredRecordCount == 1 &&
                dashboard.FilteredPayments[0].RecordId == paymentId, "Search by subtype");
            dashboard.SelectedReportYear = "2026";
            Require(dashboard.ReportTypeRows.Count == 2 &&
                dashboard.ReportBenefitSubtypeRows.Count == 1 &&
                dashboard.ReportBenefitSubtypeRows[0].PaymentType == "OTB" &&
                dashboard.ReportBenefitSubtypeRows[0].Total == Currency(25.25m) &&
                dashboard.ReportRefundSubtypeRows.Count == 1 &&
                dashboard.ReportRefundSubtypeRows[0].PaymentType == "Reassessment Refund" &&
                dashboard.ReportRefundSubtypeRows[0].Total == Currency(1500.75m) &&
                !dashboard.HasReportUnclassifiedSubtypeData &&
                dashboard.ReportTotal == Currency(1526m), "Separate benefit and refund subtype breakdowns");

            var comparison = dashboard.AnnualComparisonRows.Single(row => row.Year == "2026");
            Require(comparison.BenefitTotal == Currency(25.25m) &&
                comparison.RefundTotal == Currency(1500.75m) &&
                comparison.RefundPercentage == 100 &&
                Math.Abs(comparison.BenefitPercentage - (double)(25.25m / 1500.75m * 100m)) < 0.000001,
                "Annual comparison separates categories using one shared scale");

            TestPaymentEntryAssistance(userRepository, paymentRepository, dashboard,
                userId, benefitId, paymentId);

            dashboard.ShowAddPaymentCommand.Execute(null);
            dashboard.ReceivedDateText = "2022-10-14";
            dashboard.BaseYear = "2020";
            dashboard.PaymentType = PaymentRecord.Benefit;
            dashboard.PaymentSubtype = "Keyboard date test";
            dashboard.Amount = "12.34";
            dashboard.SavePaymentCommand.Execute(null);
            var typedDateRecord = paymentRepository.GetPaymentsByUser(userId).Single(
                p => p.PaymentSubtype == "Keyboard date test");
            Require(typedDateRecord.ReceivedDate == new DateOnly(2022, 10, 14),
                "Manual date input is preserved by the shared save command");
            dashboard.SelectedReportYear = "2022";
            Require(dashboard.ReportBenefitSubtypeRows.Count == 1 &&
                dashboard.ReportBenefitSubtypeRows[0].PaymentType == "Keyboard date test" &&
                dashboard.ReportBenefitSubtypeRows[0].Total == Currency(12.34m) &&
                dashboard.HasNoReportRefundSubtypeData && dashboard.ReportTotal == Currency(12.34m),
                "Separate subtype breakdowns respect the selected report year");
            Require(dashboard.AnnualComparisonRows.Count == 2 &&
                dashboard.AnnualComparisonRows.Any(row => row.Year == "2026" &&
                    row.RefundTotal == Currency(1500.75m) && row.RefundPercentage == 100) &&
                dashboard.AnnualComparisonRows.Any(row => row.Year == "2022" &&
                    row.BenefitTotal == Currency(12.34m) && row.RefundTotal == Currency(0m) &&
                    Math.Abs(row.BenefitPercentage - (double)(12.34m / 1500.75m * 100m)) < 0.000001),
                "Annual comparison includes every received year regardless of the report filter");
            Require(paymentRepository.DeletePayment(typedDateRecord.RecordId, userId),
                "Delete manual date test payment");

            Require(paymentRepository.DeletePayment(benefitId, userId), "Delete benefit");

            // Test 10: Delete payment
            Require(
                paymentRepository.DeletePayment(
                    paymentId, userId),
                "Delete payment");

            paymentId = 0;

            // Test 11: Delete user
            Require(
                userRepository.DeleteUser(userId),
                "Delete user");

            userId = 0;

            RunMigrationTest(databaseService);

            Console.WriteLine();
            Console.WriteLine("ALL TESTS PASSED");
        }
        catch (Exception ex)
        {
            Console.WriteLine("TEST FAILED");
            Console.WriteLine(ex.Message);
            throw;
        }
        finally
        {
            // Remove remaining test data if a test fails.
            if (paymentId > 0 && userId > 0)
            {
                paymentRepository.DeletePayment(
                    paymentId, userId);
            }

            if (userId > 0)
            {
                userRepository.DeleteUser(userId);
            }

            Console.WriteLine("=== DATABASE TEST FINISHED ===");
        }
    }

    private static string Currency(decimal value) =>
        value.ToString("C2", CultureInfo.GetCultureInfo("en-CA"));

    private static void TestPaymentEntryAssistance(
        UserRepository users, PaymentRepository payments, DashboardViewModel dashboard,
        long userId, long benefitId, long refundId)
    {
        var candidate = new PaymentRecord
        {
            UserId = userId,
            ReceivedDate = new DateOnly(2026, 4, 15),
            BaseYear = 2025,
            PaymentType = PaymentRecord.Benefit,
            PaymentSubtype = " otb ",
            Description = "Different notes",
            Amount = 25.25m
        };
        Require(payments.FindDuplicatePayments(candidate).Single().RecordId == benefitId,
            "Duplicate detection ignores subtype casing, outer spaces and description");
        candidate.RecordId = benefitId;
        Require(payments.FindDuplicatePayments(candidate).Count == 0,
            "Duplicate detection excludes the record being edited");
        candidate.RecordId = 0;
        candidate.ReceivedDate = new DateOnly(2026, 4, 14);
        Require(payments.FindDuplicatePayments(candidate).Count == 0, "Different received date is not a duplicate");
        candidate.ReceivedDate = new DateOnly(2026, 4, 15);
        candidate.BaseYear = 2024;
        Require(payments.FindDuplicatePayments(candidate).Count == 0, "Different base year is not a duplicate");
        candidate.BaseYear = 2025;
        candidate.PaymentType = PaymentRecord.Refund;
        Require(payments.FindDuplicatePayments(candidate).Count == 0, "Different category is not a duplicate");
        candidate.PaymentType = PaymentRecord.Benefit;
        candidate.PaymentSubtype = "Other benefit";
        Require(payments.FindDuplicatePayments(candidate).Count == 0, "Different subtype is not a duplicate");
        candidate.PaymentSubtype = "OTB";
        candidate.Amount = 25.26m;
        Require(payments.FindDuplicatePayments(candidate).Count == 0, "Different amount is not a duplicate");
        candidate.Amount = 25.25m;

        long otherUser = users.AddUser("Other_" + Guid.NewGuid().ToString("N"),
            "Other", "User", new DateOnly(2000, 1, 1), "583729");
        try
        {
            candidate.UserId = otherUser;
            Require(payments.FindDuplicatePayments(candidate).Count == 0,
                "Duplicates are scoped to the unlocked user's records");
            payments.AddPayment(candidate);
            candidate.PaymentSubtype = "Other profile only";
            payments.AddPayment(candidate);
            candidate.UserId = userId;
            candidate.PaymentSubtype = "OTB";
            Require(payments.FindDuplicatePayments(candidate).Count == 1,
                "Identical records in another profile do not increase the duplicate count");

            dashboard.ShowAddPaymentCommand.Execute(null);
            dashboard.PaymentType = PaymentRecord.Benefit;
            dashboard.PaymentSubtype = "ot";
            Require(dashboard.SubtypeSuggestions.Select(s => s.Name).SequenceEqual(new[] { "OTB" }),
                "Autocomplete finds previous subtypes case-insensitively");
            dashboard.SubtypeSuggestions[0].SelectCommand.Execute(null);
            Require(dashboard.PaymentSubtype == "OTB" && !dashboard.HasSubtypeSuggestions,
                "Selecting a suggestion fills the original name and closes the list");
            dashboard.PaymentSubtype = string.Empty;
            Require(dashboard.SubtypeSuggestions.Select(s => s.Name).SequenceEqual(new[] { "OTB" }),
                "Empty query suggests only this profile's selected category");
            dashboard.PaymentType = PaymentRecord.Refund;
            dashboard.PaymentSubtype = "reassess";
            Require(dashboard.SubtypeSuggestions.Select(s => s.Name).SequenceEqual(new[] { "Reassessment Refund" }),
                "Switching category changes the available suggestions");
            dashboard.PaymentSubtype = "A completely new refund";
            Require(!dashboard.HasSubtypeSuggestions && dashboard.PaymentSubtype == "A completely new refund",
                "New user-defined subtype remains available");
        }
        finally
        {
            Require(users.DeleteUser(otherUser), "Delete second profile test data");
        }

        dashboard.ShowAddPaymentCommand.Execute(null);
        dashboard.ReceivedDateText = "2026-04-15";
        dashboard.BaseYear = "2025";
        dashboard.PaymentType = PaymentRecord.Benefit;
        dashboard.PaymentSubtype = "otb";
        dashboard.Amount = "25.25";
        dashboard.Description = "Intentional second payment";
        dashboard.SavePaymentCommand.Execute(null);
        Require(dashboard.IsDuplicateConfirmationVisible && payments.GetPaymentsByUser(userId).Count == 2,
            "A possible duplicate displays a warning without writing to the database");
        dashboard.CancelDuplicatePaymentCommand.Execute(null);
        Require(dashboard.IsAddPaymentVisible && dashboard.ReceivedDateText == "2026-04-15" &&
            dashboard.PaymentSubtype == "otb" && dashboard.Description == "Intentional second payment" &&
            payments.GetPaymentsByUser(userId).Count == 2,
            "Cancel restores the form without losing its values or saving anything");
        dashboard.SavePaymentCommand.Execute(null);
        dashboard.ConfirmDuplicatePaymentCommand.Execute(null);
        Require(dashboard.IsRecordsVisible && payments.GetPaymentsByUser(userId).Count == 3,
            "Save Anyway explicitly permits a legitimate repeated payment");
        dashboard.ConfirmDuplicatePaymentCommand.Execute(null);
        Require(payments.GetPaymentsByUser(userId).Count == 3,
            "Repeating the confirmation cannot insert the same pending payment twice");
        var duplicate = dashboard.AllPayments.Single(p => p.Description == "Intentional second payment");
        duplicate.DeleteCommand.Execute(null);
        dashboard.ConfirmDeletePaymentCommand.Execute(null);
        Require(payments.GetPaymentsByUser(userId).Count == 2, "Remove intentional duplicate test record");

        dashboard.AllPayments.Single(p => p.RecordId == benefitId).EditCommand.Execute(null);
        dashboard.SavePaymentCommand.Execute(null);
        Require(dashboard.IsRecordsVisible && payments.GetPaymentsByUser(userId).Count == 2,
            "Saving an unchanged record does not warn about itself");

        dashboard.AllPayments.Single(p => p.RecordId == refundId).EditCommand.Execute(null);
        dashboard.PaymentType = PaymentRecord.Benefit;
        dashboard.PaymentSubtype = "OTB";
        dashboard.Amount = "25.25";
        dashboard.SavePaymentCommand.Execute(null);
        Require(dashboard.IsDuplicateConfirmationVisible &&
            payments.GetPaymentById(refundId, userId)?.PaymentType == PaymentRecord.Refund,
            "Editing a record to match another record also requires confirmation");
        dashboard.CancelDuplicatePaymentCommand.Execute(null);
        dashboard.ShowPaymentRecordsCommand.Execute(null);
    }

    // A dedicated legacy database fixture: the real user's database is never
    // used for this test. It deliberately includes ambiguous and familiar names.
    private static void RunMigrationTest(DatabaseService testDatabase)
    {
        var legacy = new DatabaseService(Path.Combine(
            Path.GetDirectoryName(testDatabase.DatabasePath)!,
            "legacy-" + Guid.NewGuid().ToString("N") + ".db"));

        using (var connection = legacy.GetConnection())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
                CREATE TABLE Users (
                    user_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    username TEXT NOT NULL COLLATE NOCASE UNIQUE,
                    first_name TEXT NOT NULL,
                    last_name TEXT NOT NULL,
                    date_of_birth DATE NOT NULL,
                    pin_hash TEXT NOT NULL,
                    pin_salt TEXT NOT NULL,
                    failed_attempts INTEGER NOT NULL DEFAULT 0,
                    locked_until DATETIME DEFAULT NULL
                );
                CREATE TABLE PaymentRecord (
                    record_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id INTEGER NOT NULL REFERENCES Users(user_id),
                    received_date DATE NOT NULL,
                    base_year INTEGER NOT NULL CHECK (base_year BETWEEN 1867 AND 2200),
                    payment_type TEXT NOT NULL CHECK (length(trim(payment_type)) > 0),
                    description TEXT DEFAULT NULL,
                    amount INTEGER NOT NULL
                );
                CREATE INDEX idx_payment_user_date ON PaymentRecord(user_id, received_date);
                CREATE INDEX idx_payment_user_year ON PaymentRecord(user_id, base_year);
                INSERT INTO Users (user_id, username, first_name, last_name, date_of_birth, pin_hash, pin_salt)
                    VALUES (1, 'legacy', 'Legacy', 'User', '2000-01-01', 'hash', 'salt'),
                           (2, 'legacy2', 'Another', 'User', '2000-01-01', 'hash2', 'salt2');
                INSERT INTO PaymentRecord (record_id,user_id,received_date,base_year,payment_type,description,amount)
                    VALUES (7,1,'2022-10-14',2020,'CANADA CAI','Original notes',27975),
                           (11,1,'2025-04-15',2024,'Income Tax Refund',NULL,-400),
                           (19,2,'2026-01-01',2025,'Other payment','Private record',500),
                           (25,1,'2026-01-02',2025,'Deleted','Not retained',100);
                DELETE FROM PaymentRecord WHERE record_id = 25;";
            command.ExecuteNonQuery();
        }

        // Deliberately prevent index creation after the column has been added.
        // The failed startup must roll back every migration step.
        using (var connection = legacy.GetConnection())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "CREATE TABLE idx_payment_user_classification (x INTEGER);";
            command.ExecuteNonQuery();
        }
        RequireThrows<SqliteException>(() => legacy.InitializeDatabase(),
            "A schema failure aborts migration");
        using (var connection = legacy.GetConnection())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT payment_type FROM PaymentRecord WHERE record_id = 7;";
            Require((string?)command.ExecuteScalar() == "CANADA CAI",
                "Failed migration rolls back original payment type conversion");
            command.CommandText = "PRAGMA table_info('PaymentRecord');";
            using (var reader = command.ExecuteReader())
            {
                bool foundSubtype = false;
                while (reader.Read())
                    foundSubtype |= reader.GetString(1) == "payment_subtype";
                Require(!foundSubtype, "Failed migration rolls back the new column");
            }
            command.CommandText = "DROP TABLE idx_payment_user_classification;";
            command.ExecuteNonQuery();
        }

        legacy.InitializeDatabase();
        legacy.InitializeDatabase(); // Running migration twice must be harmless.
        var repo = new PaymentRepository(legacy);
        var users = new UserRepository(legacy);
        var original = repo.GetPaymentById(7, 1)!;
        var second = repo.GetPaymentById(11, 1)!;
        Require(original.RecordId == 7 && original.UserId == 1 &&
            original.ReceivedDate == new DateOnly(2022,10,14) && original.BaseYear == 2020 &&
            original.PaymentSubtype == "CANADA CAI" && original.PaymentType == PaymentRecord.Unclassified &&
            original.Description == "Original notes" && original.Amount == 279.75m &&
            second.PaymentSubtype == "Income Tax Refund" && second.PaymentType == PaymentRecord.Unclassified &&
            second.Description == null && second.Amount == -4m && repo.GetPaymentsByUser(1).Count == 2 &&
            repo.GetTotalAmount(1) == 275.75m, "Migration preserves values, IDs, cents, and totals without guessing");
        Require(repo.GetPaymentById(19, 1) == null &&
            repo.GetPaymentById(19, 2)?.PaymentSubtype == "Other payment" &&
            users.GetUserById(1)?.PinHash == "hash", "Migration preserves separate users and authentication data");

        var session = new SessionService();
        session.StartSession(users.GetUserById(1)!);
        var dashboard = new DashboardViewModel(session.CurrentUser!, users, repo, session,
            () => { }, () => { }, _ => { });
        Require(dashboard.UnclassifiedCount == 2 && dashboard.UnclassifiedTotal == Currency(275.75m),
            "Unclassified payments remain visible in dashboard totals");
        dashboard.SelectedReportYear = "All years";
        Require(dashboard.HasReportUnclassifiedSubtypeData &&
            dashboard.ReportUnclassifiedSubtypeRows.Count == 2 &&
            dashboard.HasNoReportBenefitSubtypeData && dashboard.HasNoReportRefundSubtypeData,
            "Unclassified payments appear in a separate report section");
        Require(dashboard.AnnualComparisonRows.All(row =>
            row.BenefitTotal == Currency(0m) && row.RefundTotal == Currency(0m) &&
            row.BenefitPercentage == 0 && row.RefundPercentage == 0),
            "Unclassified payments are not guessed or included in either chart total");
        dashboard.ReviewUnclassifiedCommand.Execute(null);
        Require(dashboard.FilteredRecordCount == 2, "Review unclassified payments");
        dashboard.FilteredPayments.Single(p => p.RecordId == 7).EditCommand.Execute(null);
        Require(dashboard.IsReviewingClassification && dashboard.PaymentType == null &&
            dashboard.PaymentSubtype == "CANADA CAI", "Review opens original subtype without guessing category");
        dashboard.SavePaymentCommand.Execute(null);
        Require(dashboard.IsAddPaymentVisible && repo.GetPaymentById(7, 1)?.PaymentType == PaymentRecord.Unclassified,
            "Review requires explicit category before saving");
        dashboard.PaymentType = PaymentRecord.Benefit;
        dashboard.SavePaymentCommand.Execute(null);
        Require(repo.GetPaymentById(7, 1)?.PaymentType == PaymentRecord.Benefit &&
            dashboard.UnclassifiedCount == 1 && dashboard.FilteredRecordCount == 1 &&
            dashboard.LifetimeBenefitTotal == Currency(279.75m), "Review saves classification and refreshes totals and filters");
        Require(dashboard.ReportBenefitSubtypeRows.Count == 1 &&
            dashboard.ReportBenefitSubtypeRows[0].PaymentType == "CANADA CAI" &&
            dashboard.ReportUnclassifiedSubtypeRows.Count == 1 &&
            dashboard.ReportUnclassifiedSubtypeRows[0].PaymentType == "Income Tax Refund",
            "Classified payment moves to the matching report section after saving");

        legacy.InitializeDatabase();
        Require(repo.GetPaymentById(7, 1)?.PaymentType == PaymentRecord.Benefit,
            "Migration does not overwrite already-reviewed records on restart");
        long newId = repo.AddPayment(new PaymentRecord
        {
            UserId = 1, ReceivedDate = new DateOnly(2026, 1, 3), BaseYear = 2025,
            PaymentType = PaymentRecord.Refund, PaymentSubtype = "Other refund", Amount = 1.00m
        });
        Require(newId > 25, "Migration preserves AUTOINCREMENT sequence");

        using (var connection = legacy.GetConnection())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"INSERT INTO PaymentRecord
                (user_id,received_date,base_year,payment_type,payment_subtype,amount)
                VALUES (1,'2026-01-01',2025,'Unclassified','Test',100);";
            RequireThrows<SqliteException>(() => command.ExecuteNonQuery(),
                "Database rejects new unclassified records after migration");
            command.CommandText = "UPDATE PaymentRecord SET payment_subtype = '' WHERE record_id = 7;";
            RequireThrows<SqliteException>(() => command.ExecuteNonQuery(),
                "Database rejects invalid subtype after migration");
            command.CommandText = "PRAGMA foreign_key_check;";
            using var reader = command.ExecuteReader();
            Require(!reader.Read(), "Migration retains foreign key integrity");
        }

        Require(users.DeleteUser(1) && repo.GetPaymentsByUser(1).Count == 0 &&
            repo.GetPaymentsByUser(2).Count == 1, "Deleting an account removes only its own payments, including unclassified records");
    }

    private static void RequireThrows<T>(Action action, string testName) where T : Exception
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is T)
        {
            Require(true, testName);
            return;
        }
        Require(false, testName);
    }

    private static void Require(
        bool condition, string testName)
    {
        if (!condition)
        {
            throw new InvalidOperationException(
                $"{testName} failed.");
        }

        Console.WriteLine($"[PASS] {testName}");
    }
}
