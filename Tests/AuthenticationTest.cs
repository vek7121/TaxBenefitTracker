
using System;
using TaxBenefitTracker.Repositories;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.Tests;

public static class AuthenticationTest
{
    public static void Run(DatabaseService databaseService)
    {
        var userRepository =
            new UserRepository(databaseService);

        var authenticationService =
            new AuthenticationService();

        var sessionService =
            new SessionService();

        long userId = 0;

        const string originalPin = "583729";
        const string newPin = "729583";

        Console.WriteLine();
        Console.WriteLine(
            "=== AUTHENTICATION TEST STARTED ===");

        try
        {
            // Test 1: PIN format
            Require(
                authenticationService.IsValidPin(originalPin) &&
                authenticationService.IsValidPin("012345") &&
                !authenticationService.IsValidPin("12345") &&
                !authenticationService.IsValidPin("1234567") &&
                !authenticationService.IsValidPin("ABC123"),
                "Validate PIN format");

            // Test 2: Create protected user
            userId = userRepository.AddUser(
                "AuthTest_" + Guid.NewGuid().ToString("N"),
                "Authentication",
                "Test",
                new DateOnly(2000, 1, 1),
                originalPin);

            Require(userId > 0, "Create protected user");

            var user =
                userRepository.GetUserById(userId)!;

            // Test 3: Verify hashed storage
            Require(
                user.PinHash != originalPin &&
                !string.IsNullOrEmpty(user.PinSalt) &&
                authenticationService.VerifyPin(
                    originalPin, user.PinHash, user.PinSalt),
                "PIN hash and salt storage");

            // Test 4: Verify automatic age
            DateOnly today =
                DateOnly.FromDateTime(DateTime.Today);

            Require(
                user.Age == today.Year - 2000,
                "Automatic age calculation");

            // Test 5: Correct PIN
            var result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    originalPin);

            Require(
                result.Success &&
                sessionService.CurrentUserId == userId,
                "Authenticate correct PIN");

            // Test 6: Lock profile
            authenticationService.LockProfile(
                sessionService);

            Require(
                !sessionService.IsAuthenticated,
                "Lock profile");

            // Test 7: Incorrect PIN
            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    "000000");

            Require(
                !result.Success &&
                !sessionService.IsAuthenticated &&
                userRepository.GetUserById(userId)!
                    .FailedAttempts == 1,
                "Reject incorrect PIN");

            // Test 8: Successful PIN resets attempts
            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    originalPin);

            Require(
                result.Success &&
                userRepository.GetUserById(userId)!
                    .FailedAttempts == 0,
                "Reset failed attempts");

            authenticationService.LockProfile(
                sessionService);

            // Test 9: Five failed attempts
            for (int i = 0; i < 5; i++)
            {
                result =
                    authenticationService.UnlockProfile(
                        userRepository,
                        sessionService,
                        userId,
                        "000000");

                if (result.Success)
                {
                    throw new InvalidOperationException(
                        "Incorrect PIN was accepted.");
                }
            }

            user = userRepository.GetUserById(userId)!;

            Require(
                user.IsLocked &&
                user.FailedAttempts == 5,
                "Five-attempt lockout");

            // Test 10: Correct PIN rejected during lockout
            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    originalPin);

            Require(
                !result.Success &&
                !sessionService.IsAuthenticated,
                "Reject authentication during lockout");

            // Test 11: Simulate expired lockout
            userRepository.UpdateAuthenticationStatus(
                userId,
                5,
                DateTimeOffset.UtcNow.AddMinutes(-1));

            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    originalPin);

            Require(
                result.Success &&
                userRepository.GetUserById(userId)!
                    .FailedAttempts == 0,
                "Authenticate after lockout expires");

            // Test 12: Reject mismatched new PIN
            result = authenticationService.ChangePin(
                userRepository,
                sessionService,
                originalPin,
                newPin,
                "111111");

            Require(
                !result.Success,
                "Reject mismatched PIN confirmation");

            // Test 13: Change PIN
            result = authenticationService.ChangePin(
                userRepository,
                sessionService,
                originalPin,
                newPin,
                newPin);

            Require(
                result.Success &&
                !sessionService.IsAuthenticated,
                "Change PIN and end session");

            // Test 14: Reject old PIN
            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    originalPin);

            Require(
                !result.Success,
                "Reject previous PIN");

            // Test 15: Authenticate new PIN
            result =
                authenticationService.UnlockProfile(
                    userRepository,
                    sessionService,
                    userId,
                    newPin);

            Require(
                result.Success &&
                sessionService.IsAuthenticated,
                "Authenticate new PIN");

            Console.WriteLine();
            Console.WriteLine(
                "ALL AUTHENTICATION TESTS PASSED");
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "AUTHENTICATION TEST FAILED");

            Console.WriteLine(ex.Message);

            throw;
        }
        finally
        {
            sessionService.EndSession();

            if (userId > 0)
            {
                userRepository.DeleteUser(userId);
            }

            Console.WriteLine(
                "=== AUTHENTICATION TEST FINISHED ===");
        }
    }

    private static void Require(
        bool condition,
        string testName)
    {
        if (!condition)
        {
            throw new InvalidOperationException(
                $"{testName} failed.");
        }

        Console.WriteLine($"[PASS] {testName}");
    }
}
