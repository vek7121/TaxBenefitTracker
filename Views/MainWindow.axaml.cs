using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using TaxBenefitTracker.Services;
using TaxBenefitTracker.ViewModels;

namespace TaxBenefitTracker.Views;

public partial class MainWindow : Window
{
    private readonly IdleLockPolicy _idle = new();
    private readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private MainViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(InputElement.KeyDownEvent, OnInput, RoutingStrategies.Tunnel, true);
        AddHandler(InputElement.PointerPressedEvent, OnInput, RoutingStrategies.Tunnel, true);
        AddHandler(InputElement.PointerMovedEvent, OnInput, RoutingStrategies.Tunnel, true);
        AddHandler(InputElement.PointerWheelChangedEvent, OnInput, RoutingStrategies.Tunnel, true);
        _idleTimer.Tick += (_, _) => CheckIdle(false);
        Opened += (_, _) =>
        {
            _viewModel = DataContext as MainViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += SessionChanged;
                _viewModel.Settings.Changed += ResetIdle;
            }
            ResetIdle();
            _idleTimer.Start();
        };
        Activated += (_, _) => CheckIdle(false);
        Closed += (_, _) =>
        {
            _idleTimer.Stop();
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= SessionChanged;
                _viewModel.Settings.Changed -= ResetIdle;
            }
        };
    }

    private void SessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsAuthenticated))
            ResetIdle();
    }

    private void ResetIdle() => _idle.Reset(DateTimeOffset.UtcNow);

    private void OnInput(object? sender, RoutedEventArgs e)
    {
        if (CheckIdle(true)) e.Handled = true;
    }

    private bool CheckIdle(bool activity)
    {
        if (_viewModel == null || !_viewModel.IsAuthenticated)
        {
            ResetIdle();
            return false;
        }
        if (!_idle.Observe(DateTimeOffset.UtcNow, _viewModel.Settings.Current, activity))
            return false;
        _viewModel.LockForInactivity();
        return true;
    }

    // A native picker can pause the dispatcher. Check elapsed time before
    // accepting its result, even if the timer has not yet fired.
    public bool CheckSessionAfterPicker()
    {
        CheckIdle(false);
        return _viewModel?.IsAuthenticated == true;
    }
}
