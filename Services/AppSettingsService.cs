using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TaxBenefitTracker.Services;

// Application-wide settings, independent of any user profile or payment data.
public sealed record AppPreferences(string Theme = "System", int LockMinutes = 5,
    bool LockAfterPause = true)
{
    public static string[] Themes { get; } = new[] { "System", "Light", "Dark" };
    public static int[] LockOptions { get; } = new[] { 1, 5, 10, 15, 30, 0 };
    public bool IsValid() => Themes.Contains(Theme) && LockOptions.Contains(LockMinutes);
}

public sealed class AppSettingsService
{
    private readonly string? _path;
    public AppPreferences Current { get; private set; } = new();
    public event Action? Changed;

    // A null path is an in-memory store for isolated tests.
    public AppSettingsService(string? path = null)
    {
        _path = path;
        if (path == null || !File.Exists(path))
            return;
        try
        {
            var loaded = JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(path));
            if (loaded != null && loaded.IsValid())
                Current = loaded;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (JsonException) { }
        // Corrupt or inaccessible settings fall back to safe defaults.
    }

    public void Save(AppPreferences preferences)
    {
        if (!preferences.IsValid())
            throw new ArgumentException("Choose a valid theme and lock interval.");
        if (_path != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(preferences,
                    new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, _path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
        Current = preferences;
        Changed?.Invoke();
    }
}

// Uses an explicit clock so idle behavior can be verified without a UI or sleep.
public sealed class IdleLockPolicy
{
    private DateTimeOffset _lastActivity;
    private DateTimeOffset _lastObservation;

    public void Reset(DateTimeOffset now)
    {
        _lastActivity = now;
        _lastObservation = now;
    }

    // A large dispatcher gap may indicate sleep, suspension or an unresponsive UI.
    // This is intentionally conservative and is not an OS sleep notification.
    public bool Observe(DateTimeOffset now, AppPreferences settings, bool activity)
    {
        bool overdue = (settings.LockMinutes > 0 &&
            now - _lastActivity >= TimeSpan.FromMinutes(settings.LockMinutes)) ||
            (settings.LockAfterPause && now - _lastObservation >= TimeSpan.FromSeconds(15));
        // Be conservative if the system clock moves backwards.
        if (now < _lastObservation)
            overdue = settings.LockMinutes > 0 || settings.LockAfterPause;
        _lastObservation = now;
        if (activity)
            _lastActivity = now;
        return overdue;
    }
}
