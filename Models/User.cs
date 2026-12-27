
using System;

namespace TaxBenefitTracker.Models;

public class User
{
    public long UserId { get; set; }

    public string Username { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public DateOnly DateOfBirth { get; set; }

    public string PinHash { get; set; } = string.Empty;

    public string PinSalt { get; set; } = string.Empty;

    public int FailedAttempts { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    // Automatically calculate full name
    public string FullName =>
        $"{FirstName} {LastName}".Trim();

    // Automatically calculate age
    public int? Age
    {
        get
        {
            DateOnly today =
                DateOnly.FromDateTime(DateTime.Today);

            if (DateOfBirth == default ||
                DateOfBirth > today)
            {
                return null;
            }

            int age = today.Year - DateOfBirth.Year;

            if (DateOfBirth.AddYears(age) > today)
            {
                age--;
            }

            return age;
        }
    }

    // Check whether the user is temporarily locked
    public bool IsLocked =>
        LockedUntil.HasValue &&
        LockedUntil.Value > DateTimeOffset.UtcNow;
}
