
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Repositories;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly UserRepository _userRepository;
    private readonly PaymentRepository _paymentRepository;
    public AppSettingsService Settings { get; }

    private readonly AuthenticationService
        _authenticationService = new();

    private readonly SessionService
        _sessionService = new();

    public ObservableCollection<User> Profiles { get; }
        = new();

    // Profile selection properties

    [ObservableProperty]
    private DashboardViewModel? _dashboard;

    [ObservableProperty]
    private User? _selectedProfile;

    [ObservableProperty]
    private string _pin = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    // Registration properties

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProfileSelectionVisible))]
    private bool _isRegistrationOpen;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _firstName = string.Empty;

    [ObservableProperty]
    private string _lastName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegistrationAge))]
    private DateTimeOffset? _dateOfBirth;

    [ObservableProperty]
    private string _newPin = string.Empty;

    [ObservableProperty]
    private string _confirmPin = string.Empty;

    // Session properties

    public bool IsAuthenticated =>
        _sessionService.IsAuthenticated;

    public bool IsProfileSelectionVisible =>
        !IsAuthenticated && !IsRegistrationOpen;

    public User? CurrentUser =>
        _sessionService.CurrentUser;

    public string CurrentUserName =>
        CurrentUser?.FullName ?? string.Empty;

    public string CurrentUserAge =>
        CurrentUser?.Age is int age
            ? $"{age} years old"
            : string.Empty;

    public string RegistrationAge
    {
        get
        {
            if (!DateOfBirth.HasValue)
            {
                return "Not selected";
            }

            var user = new User
            {
                DateOfBirth = DateOnly.FromDateTime(
                    DateOfBirth.Value.Date)
            };

            return user.Age is int age
                ? $"{age} years old"
                : "Invalid date";
        }
    }

    // Constructor

    public MainViewModel()
    {
        var databaseService = new DatabaseService();
        Settings = new AppSettingsService(Path.Combine(
            Path.GetDirectoryName(databaseService.DatabasePath)!, "settings.json"));

        _userRepository = new UserRepository(
            databaseService);

        _paymentRepository = new PaymentRepository(
            databaseService);

        RefreshProfiles();
    }

    // Load user profiles

    private void RefreshProfiles(long? preferredUserId = null)
    {
        SelectedProfile = null;

        Profiles.Clear();

        foreach (var user in _userRepository.GetAllUsers())
        {
            Profiles.Add(user);
        }

        SelectedProfile = preferredUserId.HasValue
            ? Profiles.FirstOrDefault(
                user => user.UserId == preferredUserId.Value)
                ?? Profiles.FirstOrDefault()
            : Profiles.FirstOrDefault();
    }

    partial void OnSelectedProfileChanged(User? value)
    {
        Pin = string.Empty;
        StatusMessage = string.Empty;
    }

    // Unlock profile

    [RelayCommand]
    private void UnlockProfile()
    {
        if (SelectedProfile == null)
        {
            StatusMessage = "Please select a profile.";
            return;
        }

        if (!_authenticationService.IsValidPin(Pin))
        {
            StatusMessage =
                "Please enter a six-digit PIN.";

            return;
        }

        try
        {
            var result =
                _authenticationService.UnlockProfile(
                    _userRepository,
                    _sessionService,
                    SelectedProfile.UserId,
                    Pin);

            NotifySessionChanged();

            StatusMessage = result.Success
                ? string.Empty
                : result.Message;
        }
        catch (Exception)
        {
            _sessionService.EndSession();

            NotifySessionChanged();

            StatusMessage =
                "Unable to unlock the profile.";
        }
        finally
        {
            Pin = string.Empty;
        }
    }

    // Open registration form

    [RelayCommand]
    private void ShowRegistration()
    {
        if (IsAuthenticated)
        {
            return;
        }

        ClearRegistrationForm();

        Pin = string.Empty;
        StatusMessage = string.Empty;

        IsRegistrationOpen = true;
    }

    // Close registration form

    [RelayCommand]
    private void CancelRegistration()
    {
        ClearRegistrationForm();

        IsRegistrationOpen = false;
        StatusMessage = string.Empty;
    }

    // Register a new user

    [RelayCommand]
    private void RegisterProfile()
    {
        if (IsAuthenticated || !IsRegistrationOpen)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Username) ||
            string.IsNullOrWhiteSpace(FirstName) ||
            string.IsNullOrWhiteSpace(LastName))
        {
            StatusMessage =
                "Please complete all name fields.";

            return;
        }

        if (!DateOfBirth.HasValue ||
            DateOfBirth.Value.Date > DateTime.Today)
        {
            StatusMessage =
                "Please select a valid date of birth.";

            return;
        }

        if (!_authenticationService.IsValidPin(NewPin))
        {
            StatusMessage =
                "PIN must contain exactly six digits.";

            return;
        }

        if (NewPin != ConfirmPin)
        {
            StatusMessage = "PINs do not match.";
            return;
        }

        try
        {
            long userId = _userRepository.AddUser(
                Username,
                FirstName,
                LastName,
                DateOnly.FromDateTime(
                    DateOfBirth.Value.Date),
                NewPin);

            ClearRegistrationForm();

            IsRegistrationOpen = false;

            RefreshProfiles(userId);

            StatusMessage =
                "Profile created. Enter your PIN to continue.";
        }
        catch (SqliteException ex)
            when (ex.SqliteExtendedErrorCode == 2067)
        {
            StatusMessage = "Username already exists.";
        }
        catch (ArgumentException ex)
        {
            StatusMessage = ex.Message;
        }
        catch (Exception)
        {
            StatusMessage =
                "Unable to create the profile.";
        }
        finally
        {
            NewPin = string.Empty;
            ConfirmPin = string.Empty;
        }
    }

    // Lock current profile

    [RelayCommand]
    private void LockProfile()
    {
        _authenticationService.LockProfile(
            _sessionService);

        Pin = string.Empty;
        StatusMessage = string.Empty;

        NotifySessionChanged();
    }

    public void LockForInactivity()
    {
        if (!IsAuthenticated) return;
        // The existing logout clears payment drafts, confirmation state and PIN fields.
        if (Dashboard != null)
            Dashboard.LockProfileCommand.Execute(null);
        else
            LockProfile();
        StatusMessage = "Profile locked automatically. Enter your PIN to continue.";
    }

    // Switch to another profile

    [RelayCommand]
    private void SwitchProfile()
    {
        LockProfile();

        SelectedProfile = null;
    }

    // Refresh profile names after My Profile is saved.

    private void ProfileUpdated()
    {
        long? currentUserId =
            _sessionService.CurrentUserId;

        RefreshProfiles(currentUserId);

        OnPropertyChanged(nameof(CurrentUser));
        OnPropertyChanged(nameof(CurrentUserName));
        OnPropertyChanged(nameof(CurrentUserAge));
    }

    // Return to the unlock screen after a PIN change
    // or an authentication failure while changing it.

    private void ReturnToUnlock(string message)
    {
        Dashboard = null;
        Pin = string.Empty;
        StatusMessage = message;

        NotifySessionChanged();
    }

    // Clear registration fields

    private void ClearRegistrationForm()
    {
        Username = string.Empty;
        FirstName = string.Empty;
        LastName = string.Empty;
        DateOfBirth = null;
        NewPin = string.Empty;
        ConfirmPin = string.Empty;
    }

    // Notify GUI when session changes

    
    
    private void NotifySessionChanged()
    {
        if (_sessionService.CurrentUser is User user)
        {
            Dashboard = new DashboardViewModel(
                user,
                _userRepository,
                _paymentRepository,
                _sessionService,
                LockProfile,
                ProfileUpdated,
                ReturnToUnlock,
                Settings);
        }
        else
        {
            Dashboard = null;
        }

        OnPropertyChanged(nameof(IsAuthenticated));

        OnPropertyChanged(
            nameof(IsProfileSelectionVisible));

        OnPropertyChanged(nameof(CurrentUser));

        OnPropertyChanged(nameof(CurrentUserName));

        OnPropertyChanged(nameof(CurrentUserAge));
    }


}
