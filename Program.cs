
using Avalonia;
using System;
using System.IO;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Services;
using TaxBenefitTracker.Tests;

namespace TaxBenefitTracker;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Run tests in an isolated temporary database, never in your
        // real payment database. The legacy migration fixture lives here too.
        bool runAllTests = Array.Exists(args, arg => arg == "--test");
        bool runAuthTests = Array.Exists(args, arg => arg == "--test-auth");
        if (runAllTests || runAuthTests)
        {
            var testFolder = Directory.CreateTempSubdirectory("TaxBenefitTracker-tests-");
            try
            {
                var testDatabase = new DatabaseService(Path.Combine(testFolder.FullName, "test.db"));
                testDatabase.InitializeDatabase();
                Console.WriteLine("Running tests in an isolated database.");
                if (runAllTests)
                {
                    DatabaseTest.Run(testDatabase);
                    FinalFeaturesTest.Run(testDatabase);
                }
                AuthenticationTest.Run(testDatabase);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(testFolder.FullName, recursive: true);
            }
            return;
        }

        // Initialize or upgrade the real database only at normal startup.
        var databaseService = new DatabaseService();
        databaseService.InitializeDatabase();
        Console.WriteLine(databaseService.DatabasePath);

        // Launch desktop application
        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
