# TaxBenefit Tracker — convenience update

This complete source project adds three features to the previous working Benefit/Refund version, including its separate subtype breakdowns.

1. **Subtype autocomplete:** select Benefit or Refund and begin typing in the subtype field. Up to six previously used names from your own records in that category appear. Click a suggestion to fill it, or type any new name. An empty input suggests recently used names.
2. **Possible duplicate warning:** if a payment has the same received date, base year, category, subtype and exact amount as another record belonging to the same profile, the application pauses before saving. Subtype casing and outer spaces are ignored; notes do not affect the comparison. Editing excludes the record itself. Cancel restores the form; Save Anyway allows a deliberate duplicate.
3. **Annual Payment Comparison:** in Reports, compare Benefit and Refund net totals by received year on a common scale. This chart spans all recorded years, even when the detailed report is filtered to one year. Bars represent magnitude and totals retain their signs. Unclassified amounts are excluded from the two series until reviewed.

## Install

1. Quit the application and keep the original project folder intact.
2. Optional but recommended: create a private backup of your existing database with SQLite's backup command:

   ```bash
   sqlite3 "$HOME/Library/Application Support/TaxBenefitTracker/TaxBenefitTracker.db" ".backup '$HOME/Desktop/TaxBenefitTracker-before-convenience-$(date +%Y%m%d-%H%M%S).db'"
   ```

3. Extract this complete ZIP into a **new folder** and open that project folder in VS Code. Do not replace whole folders with individual files. Existing personal data is not packaged in the archive.
4. Run these commands from the extracted folder:

   ```bash
   dotnet build
   dotnet run -- --test
   dotnet run
   ```

The existing classification schema, SQLite database path, PIN/account management, manual date entry, and Enter-to-save behavior are unchanged. No additional schema migration is required for this update. Tests use an isolated temporary database. The normal application still uses the user's existing database in Application Support. Enter still saves the normal single-line form; the duplicate warning requires an explicit confirmation instead.

## Updated source files

- `Repositories/PaymentRepository.cs`
- `ViewModels/DashboardViewModel.cs`
- `Views/DashboardView.axaml`
- `Tests/DatabaseTest.cs`

All other project source files are included and unchanged. See the original classification README for details of the earlier database upgrade.

## Verification

The XML and view-model binding names were checked statically, and the duplicate-candidate SQL was executed against an in-memory SQLite test database. The C# tests contain end-to-end checks for suggestions, duplicate warning/confirmation, edit exclusion, profile isolation, and annual comparison totals. The .NET SDK is unavailable in the editing workspace, so build and C# UI/test execution must be verified on your Mac.
