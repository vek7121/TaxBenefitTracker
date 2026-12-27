
using System;
using TaxBenefitTracker.Models;

namespace TaxBenefitTracker.Services;

public class SessionService
{
    public User? CurrentUser { get; private set; }

    public bool IsAuthenticated =>
        CurrentUser != null;

    public long? CurrentUserId =>
        CurrentUser?.UserId;

    internal void StartSession(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        CurrentUser = user;
    }

    public void EndSession()
    {
        CurrentUser = null;
    }
}
