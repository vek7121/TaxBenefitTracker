# TaxBenefit Tracker — CSV and Settings update

This is the complete project, based on the previous convenience update. All previously working source files are included. No private database or settings file is included, and there is no new database migration.

## Install safely on Mac or Windows

1. Quit the app. Keep your previous source folder as a backup.
2. Extract this ZIP into a **new folder** (rather than replacing individual folders in Finder). Open that folder in VS Code.
3. Run `dotnet build` and `dotnet run -- --test`. Tests use a new temporary database and a temporary settings file, not your real records.
4. After both commands succeed, run `dotnet run`.

The app continues to load your existing SQLite database from its original Application Support directory on Mac (or LocalApplicationData on Windows). The new `settings.json` is stored beside the database. It contains only the theme, idle time and best-effort pause-lock preference, not profile information, payment records or PINs.

## Payment Records

Choose **Import CSV** or **Export CSV**. A header-only `PaymentImportTemplate.csv` is included to use as a starting point.

The accepted CSV is UTF-8, comma-separated, with these six columns in order:

```csv
received_date,base_year,payment_type,payment_subtype,description,amount
2022-10-14,2020,Benefit,CANADA CAI,,279.75
2022-04-20,2021,Refund,Income Tax Refund,"Example, optional notes",516.00
```

The example values are fictional. Dates use YYYY-MM-DD, the base year is 1867-2200, the category is exactly Benefit or Refund, the subtype is user-defined, descriptions may be blank, and amounts use a decimal point and up to two decimal places (negative amounts are supported). Quoted CSV fields can contain commas, escaped quotes (two quotation marks), or newlines. An optional UTF-8 BOM is supported.

Import displays a preview and skips invalid rows, duplicate records already in the active profile, and repeated rows within the CSV. It compares received date, base year, category, subtype (case-insensitive, ignoring outer whitespace) and exact cents. Description is not part of the duplicate key. No data is written until you select Import Valid Records. The batch is transactional, with a fresh duplicate check. A malformed header or ambiguous quoting rejects the file before import. Import is limited to 10 MB and 10,000 records per file, with the first 200 preview entries shown (issues first).

Export supports all records or the current filtered records, in UTF-8 with a BOM. The six payment fields do not include account IDs, usernames, dates of birth, PINs or hashes. Existing Unclassified records can be exported as-is but cannot be reimported until an explicit Benefit or Refund category is selected. Intentional identical payments in a CSV are skipped by the duplicate check; add them individually with Save Anyway if needed.

To mitigate spreadsheet formula injection, export prefixes formula-like text and literal initial apostrophes with an apostrophe, and import reverses that escape convention. This is not a guarantee for every spreadsheet tool. For a third-party CSV whose literal text begins with an apostrophe followed by formula-like text, double the initial apostrophe to preserve it. Keep exported financial records private: a CSV is not PIN-protected.

## Settings

The sidebar's former My Profile button is replaced with **Settings**. The single page contains:

- Appearance: System, Light, or Dark. System follows the operating system. Save Settings applies and persists the selection immediately.
- Security: automatic lock after 1, 5, 10, 15 or 30 minutes of app inactivity, or Never. Default is 5 minutes. Keyboard/pointer activity inside the app resets the timer. The optional best-effort pause lock also locks after a 15-second dispatcher pause, which may indicate sleep or suspension but can also happen after a long blocked operation or native dialog. It is not a platform power-event integration. Disable it if not desired. Never disables inactivity locking; uncheck the pause option to disable automatic locking completely.
- My Profile: existing profile editing, calculated age, change PIN, and delete account are retained.

The two preferences are application-wide on this device, so they apply to every profile. Automatic locking uses the existing session-ending flow and returns to the PIN entry screen. Unsaved forms and pending CSV previews are discarded when a profile is locked; saved records are not affected. File-picker results from a locked or changed session are discarded.

## Verification

The C# suite adds tests for import validation, preview cancellation, duplicate skipping and live duplicate rechecks, cross-profile isolation, quoted fields, filtered/all exports, text escaping, preference persistence, idle timing and refusal to confirm an import after logout. The existing database, authentication, manual date entry, autocomplete, duplicate-confirmation, and report tests remain included.

The AXAML and view-model binding names were checked statically. The workspace does not have a .NET SDK, so compilation, the C# test suite, native file pickers, actual inactivity behavior and theme switching need verification on your Mac.
