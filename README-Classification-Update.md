# TaxBenefit Tracker — Benefit / Refund update

This archive contains the full updated source project based on the ZIP you supplied. No personal database is included. Existing .NET and Avalonia package versions are unchanged.

## Install and test on your Mac

1. Quit TaxBenefit Tracker completely. Keep your original project folder as a source-code backup.
2. Make a separate backup of your current SQLite database before running the updated app. In Terminal, use SQLite's backup command (the timestamp makes the filename unique):

   ```bash
   sqlite3 "$HOME/Library/Application Support/TaxBenefitTracker/TaxBenefitTracker.db" ".backup '$HOME/Desktop/TaxBenefitTracker-before-classification-$(date +%Y%m%d-%H%M%S).db'"
   ```

   The backup contains your financial records. Keep it private and remember that deleting an account in the app does not remove any independent backups.
3. Extract this archive into a new folder and open that folder in VS Code. The project still uses the existing database location, independently of its source folder.
4. In the project terminal, run:

   ```bash
   dotnet build
   dotnet run -- --test
   ```

   The test mode now creates an isolated temporary database and deletes it when finished; it does not upgrade or modify your real database. The migration tests simulate an older database, including a failed upgrade, two users, original record IDs, and different payment names.
5. If the build and tests succeed, quit any other running instance and run:

   ```bash
   dotnet run
   ```

   Normal startup automatically upgrades the existing database in a transaction. You do not need to delete the old database, run SQL manually, or re-create your profile.

## Review old records

- Your original payment names are copied verbatim into `payment_subtype`.
- Existing records are temporarily `Unclassified`. No tax or benefit category is inferred.
- On Dashboard, choose **Review Unclassified Payments**. Click Edit on a record, choose Benefit or Refund, and save. The original name is already in the subtype field.
- Overall totals still include unclassified payments. Benefit and refund totals exclude them until review; the dashboard shows their separate total.
- New records require Benefit or Refund and a non-empty subtype. `Unclassified` is unavailable from the Add/Edit selection list.

The migration is additive, retains record IDs, integer-cent amounts and foreign keys, and runs only if the subtype column does not already exist. SQLite triggers enforce the classification rules on both new and upgraded databases. The original database should be retained; do not use the old app version against the upgraded database without restoring a separate pre-upgrade backup.

## Changed complete source files

- `Database/CreateTable.sql`
- `Models/PaymentRecord.cs`
- `Repositories/PaymentRepository.cs`
- `Services/DatabaseService.cs`
- `ViewModels/DashboardViewModel.cs`
- `Views/DashboardView.axaml`
- `Tests/DatabaseTest.cs`
- `Program.cs`

If you prefer to keep the original project folder, replace these eight files together. All other source files are unchanged. Manual received-date entry, the calendar picker, Enter-to-save, profile management, PIN authentication, and account deletion retain their existing functionality.

## Verification

The actual SQL migration and constraints were tested with SQLite using a fixture based on your original schema, including data preservation, idempotence, rollback on a schema error, foreign keys, invalid classification rejection and AUTOINCREMENT preservation. The AXAML was parsed and its binding names checked statically. This workspace does not have the .NET SDK, so the C# build, compiled Avalonia bindings and C# test suite still need to be run on your Mac using the commands above.
