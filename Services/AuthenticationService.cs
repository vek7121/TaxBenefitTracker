
using System;
using System.Security.Cryptography;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Repositories;

namespace TaxBenefitTracker.Services;

public class AuthenticationService
{
    private const int PinLength = 6;
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 600_000;

    public const int MaxFailedAttempts = 5;
    public const int LockoutMinutes = 5;

    private static readonly object AuthLock = new();

    // ==========================================
    // VALIDATE PIN
    // ==========================================

    public bool IsValidPin(string pin)
    {
        if (string.IsNullOrEmpty(pin) ||
            pin.Length != PinLength)
        {
            return false;
        }

        foreach (char character in pin)
        {
            if (character < '0' || character > '9')
            {
                return false;
            }
        }

        return true;
    }

    // ==========================================
    // HASH PIN
    // ==========================================

    public (string Hash, string Salt) HashPin(string pin)
    {
        if (!IsValidPin(pin))
        {
            throw new ArgumentException(
                "PIN must contain exactly six digits.");
        }

        byte[] salt =
            RandomNumberGenerator.GetBytes(SaltSize);

        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            pin,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            HashSize);

        return (
            Convert.ToBase64String(hash),
            Convert.ToBase64String(salt)
        );
    }

    // ==========================================
    // VERIFY PIN HASH
    // ==========================================

    public bool VerifyPin(
        string pin,
        string storedHash,
        string storedSalt)
    {
        if (!IsValidPin(pin))
        {
            return false;
        }

        try
        {
            byte[] salt =
                Convert.FromBase64String(storedSalt);

            byte[] expectedHash =
                Convert.FromBase64String(storedHash);

            if (salt.Length != SaltSize ||
                expectedHash.Length != HashSize)
            {
                return false;
            }

            byte[] enteredHash =
                Rfc2898DeriveBytes.Pbkdf2(
                    pin,
                    salt,
                    Iterations,
                    HashAlgorithmName.SHA256,
                    HashSize);

            return CryptographicOperations.FixedTimeEquals(
                enteredHash,
                expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    // ==========================================
    // UNLOCK USER PROFILE
    // ==========================================

    public (bool Success, string Message) UnlockProfile(
        UserRepository userRepository,
        SessionService sessionService,
        long userId,
        string pin)
    {
        lock (AuthLock)
        {
            // End any previous session.
            sessionService.EndSession();

            var result = Authenticate(
                userRepository, userId, pin);

            if (!result.Success)
            {
                return (false, result.Message);
            }

            sessionService.StartSession(result.User!);

            return (true, "Profile unlocked successfully.");
        }
    }

    // ==========================================
    // AUTHENTICATE USER
    // ==========================================

    private (bool Success, string Message, User? User)
        Authenticate(
            UserRepository userRepository,
            long userId,
            string pin)
    {
        var user = userRepository.GetUserById(userId);

        if (user == null)
        {
            return (false, "User not found.", null);
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;

        // Check active lockout.
        if (user.LockedUntil.HasValue &&
            user.LockedUntil.Value > now)
        {
            int remainingSeconds = (int)Math.Ceiling(
                (user.LockedUntil.Value - now).TotalSeconds);

            return (
                false,
                $"Profile locked. Try again in " +
                $"{remainingSeconds} seconds.",
                null
            );
        }

        // Reset expired lockout.
        if (user.LockedUntil.HasValue)
        {
            if (!userRepository.UpdateAuthenticationStatus(
                userId, 0, null))
            {
                return (
                    false,
                    "Unable to reset authentication status.",
                    null
                );
            }

            user.FailedAttempts = 0;
            user.LockedUntil = null;
        }

        // Validate PIN.
        if (VerifyPin(pin, user.PinHash, user.PinSalt))
        {
            if (!userRepository.UpdateAuthenticationStatus(
                userId, 0, null))
            {
                return (
                    false,
                    "Unable to update authentication status.",
                    null
                );
            }

            user.FailedAttempts = 0;
            user.LockedUntil = null;

            return (true, "Authentication successful.", user);
        }

        // Incorrect PIN.
        int attempts = user.FailedAttempts + 1;

        if (attempts >= MaxFailedAttempts)
        {
            DateTimeOffset lockedUntil =
                now.AddMinutes(LockoutMinutes);

            if (!userRepository.UpdateAuthenticationStatus(
                userId,
                attempts,
                lockedUntil))
            {
                return (
                    false,
                    "Unable to update authentication status.",
                    null
                );
            }

            return (
                false,
                "Too many failed attempts. " +
                "Profile locked for five minutes.",
                null
            );
        }

        if (!userRepository.UpdateAuthenticationStatus(
            userId, attempts, null))
        {
            return (
                false,
                "Unable to update authentication status.",
                null
            );
        }

        int remainingAttempts =
            MaxFailedAttempts - attempts;

        return (
            false,
            $"Incorrect PIN. {remainingAttempts} " +
            "attempt(s) remaining.",
            null
        );
    }

    // ==========================================
    // CHANGE PIN
    // ==========================================

    public (bool Success, string Message) ChangePin(
        UserRepository userRepository,
        SessionService sessionService,
        string currentPin,
        string newPin,
        string confirmPin)
    {
        lock (AuthLock)
        {
            if (!sessionService.IsAuthenticated ||
                !sessionService.CurrentUserId.HasValue)
            {
                return (
                    false,
                    "Authentication is required."
                );
            }

            if (!IsValidPin(newPin))
            {
                return (
                    false,
                    "New PIN must contain exactly six digits."
                );
            }

            if (newPin != confirmPin)
            {
                return (false, "New PINs do not match.");
            }

            long userId =
                sessionService.CurrentUserId.Value;

            var result = Authenticate(
                userRepository,
                userId,
                currentPin);

            if (!result.Success)
            {
                sessionService.EndSession();

                return (false, result.Message);
            }

            if (currentPin == newPin)
            {
                return (
                    false,
                    "New PIN must be different from current PIN."
                );
            }

            bool updated = userRepository.UpdatePin(
                userId, newPin);

            if (!updated)
            {
                sessionService.EndSession();

                return (false, "Unable to update PIN.");
            }

            // Require authentication with the new PIN.
            sessionService.EndSession();

            return (
                true,
                "PIN changed successfully. " +
                "Please unlock your profile again."
            );
        }
    }

    // ==========================================
    // LOCK PROFILE
    // ==========================================

    public void LockProfile(SessionService sessionService)
    {
        lock (AuthLock)
        {
            sessionService.EndSession();
        }
    }
}
