using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace TaxBenefitTracker.Services;

public class DatabaseService
{
    private readonly string _databasePath;
    private readonly string _connectionString;

    public string DatabasePath => _databasePath;

    public DatabaseService() : this(Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "TaxBenefitTracker", "TaxBenefitTracker.db"))
    {
    }

    // An explicit path allows tests to use an isolated database.
    public DatabaseService(string databasePath)
    {
        _databasePath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            ForeignKeys = true
        }.ToString();
    }

    public SqliteConnection GetConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        return connection;
    }

    public void InitializeDatabase()
    {
        string sqlPath = Path.Combine(
            AppContext.BaseDirectory,
            "Database",
            "CreateTable.sql");

        string sql = File.ReadAllText(sqlPath);

        using var connection = GetConnection();
        using var transaction = connection.BeginTransaction();

        // SQLite DDL is transactional. If any step fails, neither the
        // new column nor the conversion of existing records is committed.
        bool paymentTableExists = false;
        bool hasSubtype = false;
        using (var inspect = connection.CreateCommand())
        {
            inspect.Transaction = transaction;
            inspect.CommandText = "PRAGMA table_info('PaymentRecord');";
            using var reader = inspect.ExecuteReader();
            while (reader.Read())
            {
                paymentTableExists = true;
                if (string.Equals(reader.GetString(1), "payment_subtype",
                    StringComparison.OrdinalIgnoreCase))
                    hasSubtype = true;
            }
        }

        if (paymentTableExists && !hasSubtype)
        {
            using var migrate = connection.CreateCommand();
            migrate.Transaction = transaction;
            // Adding a column in place preserves row IDs, foreign keys,
            // indexes, autoincrement state, and all other stored values.
            // Never infer categories from names: retain each old name
            // verbatim as the subtype, even if it looks unambiguous.
            migrate.CommandText = @"
                ALTER TABLE PaymentRecord
                    ADD COLUMN payment_subtype TEXT NOT NULL DEFAULT '';
                UPDATE PaymentRecord
                    SET payment_subtype = payment_type,
                        payment_type = 'Unclassified';";
            migrate.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;

        command.CommandText = sql;
        command.ExecuteNonQuery();
        transaction.Commit();
    }
}
