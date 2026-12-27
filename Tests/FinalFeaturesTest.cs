using System;
using System.IO;
using System.Linq;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Repositories;
using TaxBenefitTracker.Services;
using TaxBenefitTracker.ViewModels;

namespace TaxBenefitTracker.Tests;

public static class FinalFeaturesTest
{
    public static void Run(DatabaseService database)
    {
        Console.WriteLine("=== CSV AND SETTINGS TESTS ===");
        TestSettings(database);
        TestIdle();
        var users = new UserRepository(database);
        var payments = new PaymentRepository(database);
        long first = users.AddUser("Csv_" + Guid.NewGuid().ToString("N"),
            "Test", "One", new DateOnly(2000, 1, 1), "583729");
        long other = users.AddUser("Csv_" + Guid.NewGuid().ToString("N"),
            "Test", "Two", new DateOnly(2000, 1, 1), "583729");
        try
        {
            var existing = new PaymentRecord {
                UserId = first, ReceivedDate = new DateOnly(2022, 10, 14), BaseYear = 2020,
                PaymentType = PaymentRecord.Benefit, PaymentSubtype = "OTB", Amount = 50m
            };
            payments.AddPayment(existing);
            payments.AddPayment(new PaymentRecord {
                UserId = other, ReceivedDate = new DateOnly(2022, 10, 15), BaseYear = 2020,
                PaymentType = PaymentRecord.Refund, PaymentSubtype = "Refund, special", Amount = -12.34m
            });
            string header = "received_date,base_year,payment_type,payment_subtype,description,amount\n";
            string csv = header +
                "2022-10-14,2020,Benefit,otb,duplicate,50.00\n" +
                "2022-10-15,2020,Refund,\"Refund, special\",\"Two lines\nwith \"\"quotes\"\"\",-12.34\n" +
                "2022-10-15,2020,Refund,\"refund, special\",duplicate,-12.34\n" +
                "2022-02-30,2020,Benefit,GST,,5.00\n" +
                "2022-10-16,1800,Benefit,GST,,5.00\n" +
                "2022-10-16,2020,Benefit,GST,,5.001\n" +
                "2022-10-16,2020,Unclassified,GST,,5.00\n";
            var session = new SessionService();
            session.StartSession(users.GetUserById(first)!);
            var settings = new AppSettingsService();
            var vm = new DashboardViewModel(session.CurrentUser!, users, payments, session,
                session.EndSession, () => { }, _ => { }, settings);
            vm.ShowPaymentRecordsCommand.Execute(null);
            vm.BeginCsvImport(new StringReader(csv));
            Require(vm.IsCsvImportVisible && vm.CsvValidCount == 1 &&
                vm.CsvPreviewRows.Count(r => r.Result.StartsWith("Duplicate")) == 2 &&
                vm.CsvPreviewRows.Count(r => r.Result.StartsWith("Invalid")) == 4 &&
                payments.GetPaymentsByUser(first).Count == 1,
                "Preview validates rows, identifies duplicates, and writes nothing");
            vm.ShowPaymentRecordsCommand.Execute(null);
            Require(!vm.IsCsvImportVisible && vm.CsvValidCount == 0 &&
                payments.GetPaymentsByUser(first).Count == 1, "Cancel discards preview");
            vm.BeginCsvImport(new StringReader(csv));
            vm.ConfirmCsvImportCommand.Execute(null);
            var imported = payments.GetPaymentsByUser(first).Single(p => p.PaymentType == PaymentRecord.Refund);
            Require(imported.Amount == -12.34m && imported.PaymentSubtype == "Refund, special" &&
                imported.Description == "Two lines\nwith \"quotes\"" &&
                vm.TotalRecords == 2 && payments.GetPaymentsByUser(other).Count == 1,
                "Import preserves quoted commas, multiline text, negative cents and profile isolation");
            vm.BeginCsvImport(new StringReader(csv));
            Require(vm.CsvValidCount == 0 && !vm.CanImportCsv, "Repeated CSV does not create duplicate records");
            vm.ShowPaymentRecordsCommand.Execute(null);

            // Transaction-time recheck: the same record already exists after preview.
            Require(payments.ImportUniquePayments(first, new[] { imported }) == 0,
                "Batch import rechecks live duplicates");
            var foreign = payments.GetPaymentsByUser(other)[0];
            bool rejected = false;
            try { payments.ImportUniquePayments(first, new[] { foreign }); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected && payments.GetPaymentsByUser(first).Count == 2,
                "Batch cannot write another profile's payments");

            vm.ClearFiltersCommand.Execute(null);
            vm.SelectedPaymentType = vm.PaymentTypeOptions.Single(t => t.Value == PaymentRecord.Refund);
            vm.ShowCsvExportCommand.Execute(null);
            vm.ExportFilteredOnly = true;
            using var output = new StringWriter();
            Require(vm.WriteCsvExport(output) == 1, "CSV export respects current filters");
            var roundTrip = PaymentCsvService.Preview(new StringReader(output.ToString()),
                other, Array.Empty<PaymentRecord>(), new DateOnly(2026, 12, 27));
            Require(roundTrip.ValidPayments.Single().Description == imported.Description &&
                roundTrip.ValidPayments.Single().UserId == other &&
                roundTrip.ValidPayments.Single().Amount == imported.Amount,
                "CSV export round-trips without exposing original account identity");
            vm.ExportFilteredOnly = false;
            using var all = new StringWriter();
            Require(vm.WriteCsvExport(all) == 2, "Export all includes only authenticated profile records");

            var formula = new PaymentRecord {
                UserId = first, ReceivedDate = new DateOnly(2022, 10, 16), BaseYear = 2020,
                PaymentType = PaymentRecord.Benefit, PaymentSubtype = "=1+1",
                Description = "'Literal note", Amount = 1m
            };
            using var formulaCsv = new StringWriter();
            PaymentCsvService.Write(formulaCsv, new[] { formula });
            var safe = PaymentCsvService.Preview(new StringReader(formulaCsv.ToString()),
                first, Array.Empty<PaymentRecord>(), new DateOnly(2026, 12, 27));
            Require(formulaCsv.ToString().Contains("\"'=1+1\"") &&
                safe.ValidPayments.Single().PaymentSubtype == formula.PaymentSubtype &&
                safe.ValidPayments.Single().Description == formula.Description,
                "Spreadsheet-formula protection round-trips escaped text");

            vm.ShowSettingsCommand.Execute(null);
            vm.SelectedTheme = "Light";
            vm.SelectedLockInterval = "10 minutes";
            vm.LockAfterPause = false;
            vm.SavePreferencesCommand.Execute(null);
            Require(vm.IsSettingsVisible && vm.ProfileUsername == session.CurrentUser!.Username &&
                settings.Current == new AppPreferences("Light", 10, false),
                "Settings contains the profile and saves appearance and security");

            vm.ShowPaymentRecordsCommand.Execute(null);
            vm.BeginCsvImport(new StringReader(header + "2022-10-16,2020,Benefit,GST,,5.00\n"));
            vm.LockProfileCommand.Execute(null);
            vm.ConfirmCsvImportCommand.Execute(null);
            Require(!session.IsAuthenticated && vm.CsvValidCount == 0 &&
                payments.GetPaymentsByUser(first).Count == 2,
                "Lock clears pending import and prevents a post-lock write");
        }
        finally
        {
            users.DeleteUser(first);
            users.DeleteUser(other);
        }
        Console.WriteLine("=== CSV AND SETTINGS TESTS PASSED ===");
    }

    private static void TestSettings(DatabaseService database)
    {
        string path = Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "settings-test.json");
        var settings = new AppSettingsService(path);
        Require(settings.Current == new AppPreferences(), "Safe initial settings");
        bool notified = false;
        settings.Changed += () => notified = true;
        settings.Save(new AppPreferences("Dark", 15, false));
        Require(notified && new AppSettingsService(path).Current ==
            new AppPreferences("Dark", 15, false), "Preferences persist and notify");
        File.WriteAllText(path, "not valid JSON");
        Require(new AppSettingsService(path).Current == new AppPreferences(), "Corrupt settings use defaults");
    }

    private static void TestIdle()
    {
        var idle = new IdleLockPolicy();
        var start = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var policy = new AppPreferences("System", 5, false);
        idle.Reset(start);
        Require(!idle.Observe(start.AddMinutes(4), policy, true) &&
            !idle.Observe(start.AddMinutes(8), policy, false) &&
            idle.Observe(start.AddMinutes(9), policy, true), "Activity resets lock timer; overdue activity still locks");
        idle.Reset(start);
        Require(idle.Observe(start.AddSeconds(20), new AppPreferences("System", 0, true), false),
            "Extended pause triggers best-effort lock");
        idle.Reset(start);
        Require(!idle.Observe(start.AddHours(2), new AppPreferences("System", 0, false), false),
            "Never with pause lock disabled does not automatically lock");
    }

    private static void Require(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name + " failed.");
        Console.WriteLine("[PASS] " + name);
    }
}
