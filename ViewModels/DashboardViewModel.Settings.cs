using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.ViewModels;

public partial class DashboardViewModel
{
    private readonly AppSettingsService _settings;
    public IReadOnlyList<string> ThemeOptions => AppPreferences.Themes;
    public IReadOnlyList<string> LockIntervalOptions { get; } =
        AppPreferences.LockOptions.Select(n => n == 0 ? "Never" :
            n == 1 ? "1 minute" : $"{n} minutes").ToArray();

    [ObservableProperty]
    private string _selectedTheme = "System";
    [ObservableProperty]
    private string _selectedLockInterval = "5 minutes";
    [ObservableProperty]
    private bool _lockAfterPause = true;
    [ObservableProperty]
    private string _preferencesStatus = string.Empty;

    private void LoadPreferences()
    {
        SelectedTheme = _settings.Current.Theme;
        SelectedLockInterval = LockIntervalOptions[
            Array.IndexOf(AppPreferences.LockOptions, _settings.Current.LockMinutes)];
        LockAfterPause = _settings.Current.LockAfterPause;
        PreferencesStatus = string.Empty;
    }

    [RelayCommand]
    private void SavePreferences()
    {
        if (!RequireSession() || !IsSettingsVisible) return;
        int index = Array.IndexOf(LockIntervalOptions.ToArray(), SelectedLockInterval);
        if (index < 0)
        {
            PreferencesStatus = "Choose a lock interval.";
            return;
        }
        try
        {
            _settings.Save(new AppPreferences(SelectedTheme,
                AppPreferences.LockOptions[index], LockAfterPause));
            PreferencesStatus = "Settings saved successfully.";
        }
        catch (Exception)
        {
            PreferencesStatus = "Unable to save settings. Please try again.";
        }
    }
}
