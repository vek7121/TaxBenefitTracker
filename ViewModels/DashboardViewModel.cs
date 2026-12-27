using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Repositories;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly long _userId;
    private readonly UserRepository _userRepository;
    private readonly PaymentRepository _paymentRepository;
    private readonly SessionService _sessionService;
    private readonly Action _lockProfile;
    private readonly Action _profileUpdated;
    private readonly Action<string> _returnToUnlock;
    private readonly AuthenticationService _authenticationService = new();

    private static readonly CultureInfo CurrencyCulture =
        CultureInfo.GetCultureInfo("en-CA");

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _age = string.Empty;

    public int CurrentYear => DateTime.Today.Year;

    // Dashboard statistics
    [ObservableProperty]
    private string _lifetimeTotal = "$0.00";

    [ObservableProperty]
    private string _currentYearTotal = "$0.00";

    [ObservableProperty]
    private string _lifetimeBenefitTotal = "$0.00";

    [ObservableProperty]
    private string _lifetimeRefundTotal = "$0.00";

    [ObservableProperty]
    private string _unclassifiedTotal = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnclassifiedPayments))]
    [NotifyPropertyChangedFor(nameof(ClassificationReviewMessage))]
    private int _unclassifiedCount;

    public bool HasUnclassifiedPayments => UnclassifiedCount > 0;
    public string ClassificationReviewMessage =>
        $"{UnclassifiedCount} existing payment(s) need a Benefit or Refund classification.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPayments))]
    [NotifyPropertyChangedFor(nameof(HasNoPayments))]
    private int _totalRecords;

    [ObservableProperty]
    private IReadOnlyList<PaymentRow> _recentPayments =
        Array.Empty<PaymentRow>();

    [ObservableProperty]
    private IReadOnlyList<PaymentRow> _allPayments =
        Array.Empty<PaymentRow>();

    [ObservableProperty]
    private IReadOnlyList<AnnualPaymentRow> _annualPayments =
        Array.Empty<AnnualPaymentRow>();

    public bool HasPayments => TotalRecords > 0;
    public bool HasNoPayments => TotalRecords == 0;

    // Payment Records filters (dashboard totals remain unfiltered)
    private const string AllYears = "All years";
    private const string DefaultSort = "Newest first";
    private static readonly PaymentTypeFilter AllTypes =
        new("All payment types", null);
    private static readonly PaymentTypeFilter AllSubtypes =
        new("All subtypes", null);

    private bool _refreshingFilters;

    [ObservableProperty]
    private string? _searchText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<string> _receivedYearOptions = new[] { AllYears };

    [ObservableProperty]
    private string? _selectedReceivedYear = AllYears;

    [ObservableProperty]
    private IReadOnlyList<string> _baseYearOptions = new[] { AllYears };

    [ObservableProperty]
    private string? _selectedBaseYear = AllYears;

    [ObservableProperty]
    private IReadOnlyList<PaymentTypeFilter> _paymentTypeOptions =
        new[] { AllTypes };

    [ObservableProperty]
    private PaymentTypeFilter? _selectedPaymentType = AllTypes;

    [ObservableProperty]
    private IReadOnlyList<PaymentTypeFilter> _paymentSubtypeOptions =
        new[] { AllSubtypes };

    [ObservableProperty]
    private PaymentTypeFilter? _selectedPaymentSubtype = AllSubtypes;

    public IReadOnlyList<string> SortOptions { get; } = new[]
    {
        DefaultSort, "Oldest first", "Highest amount", "Lowest amount",
        "Base year (newest)", "Base year (oldest)", "Payment type (A-Z)",
        "Subtype (A-Z)"
    };

    [ObservableProperty]
    private string? _selectedSort = DefaultSort;

    [ObservableProperty]
    private IReadOnlyList<PaymentRow> _filteredPayments =
        Array.Empty<PaymentRow>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatchingPayments))]
    private int _filteredRecordCount;

    [ObservableProperty]
    private string _filteredTotal = "$0.00";

    [ObservableProperty]
    private string _filterSummary = string.Empty;

    public bool HasNoMatchingPayments => FilteredRecordCount == 0;

    // Reports
    private bool _refreshingReport;

    [ObservableProperty]
    private IReadOnlyList<string> _reportYearOptions = new[] { AllYears };

    [ObservableProperty]
    private string? _selectedReportYear;

    [ObservableProperty]
    private string _reportPeriodLabel = "All received payments";

    [ObservableProperty]
    private string _reportTotal = "$0.00";

    [ObservableProperty]
    private int _reportRecordCount;

    [ObservableProperty]
    private string _reportAverage = "$0.00";

    [ObservableProperty]
    private string _reportLargestPayment = "$0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReportData))]
    [NotifyPropertyChangedFor(nameof(HasNoReportData))]
    private IReadOnlyList<PaymentRow> _reportPayments =
        Array.Empty<PaymentRow>();

    [ObservableProperty]
    private IReadOnlyList<PaymentTypeReportRow> _reportTypeRows =
        Array.Empty<PaymentTypeReportRow>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoReportBenefitSubtypeData))]
    private IReadOnlyList<PaymentTypeReportRow> _reportBenefitSubtypeRows =
        Array.Empty<PaymentTypeReportRow>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoReportRefundSubtypeData))]
    private IReadOnlyList<PaymentTypeReportRow> _reportRefundSubtypeRows =
        Array.Empty<PaymentTypeReportRow>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReportUnclassifiedSubtypeData))]
    private IReadOnlyList<PaymentTypeReportRow> _reportUnclassifiedSubtypeRows =
        Array.Empty<PaymentTypeReportRow>();

    [ObservableProperty]
    private IReadOnlyList<AnnualReportRow> _annualReportRows =
        Array.Empty<AnnualReportRow>();

    [ObservableProperty]
    private IReadOnlyList<AnnualComparisonRow> _annualComparisonRows =
        Array.Empty<AnnualComparisonRow>();

    public bool HasReportData => ReportPayments.Count > 0;
    public bool HasNoReportData => ReportPayments.Count == 0;
    public bool HasNoReportBenefitSubtypeData => ReportBenefitSubtypeRows.Count == 0;
    public bool HasNoReportRefundSubtypeData => ReportRefundSubtypeRows.Count == 0;
    public bool HasReportUnclassifiedSubtypeData => ReportUnclassifiedSubtypeRows.Count > 0;

    // My Profile
    [ObservableProperty]
    private string _profileUsername = string.Empty;

    [ObservableProperty]
    private string _profileFirstName = string.Empty;

    [ObservableProperty]
    private string _profileLastName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileAge))]
    private DateTimeOffset? _profileDateOfBirth;

    [ObservableProperty]
    private string _currentPin = string.Empty;

    [ObservableProperty]
    private string _profileNewPin = string.Empty;

    [ObservableProperty]
    private string _profileConfirmPin = string.Empty;

    [ObservableProperty]
    private string _profileStatusMessage = string.Empty;

    [ObservableProperty]
    private string _deleteAccountPin = string.Empty;

    [ObservableProperty]
    private string _deleteAccountConfirmation = string.Empty;

    [ObservableProperty]
    private string _deleteAccountStatusMessage = string.Empty;

    public string ProfileAge
    {
        get
        {
            if (!ProfileDateOfBirth.HasValue)
                return "Not selected";

            var user = new User
            {
                DateOfBirth = DateOnly.FromDateTime(
                    ProfileDateOfBirth.Value.Date)
            };

            return user.Age is int age
                ? $"{age} years old"
                : "Invalid date";
        }
    }

    partial void OnSelectedReportYearChanged(string? value)
    {
        if (!_refreshingReport)
            RefreshReport();
    }

    partial void OnSearchTextChanged(string? value) => ApplyFilters();
    partial void OnSelectedReceivedYearChanged(string? value) => ApplyFilters();
    partial void OnSelectedBaseYearChanged(string? value) => ApplyFilters();
    partial void OnSelectedPaymentTypeChanged(PaymentTypeFilter? value)
    {
        if (_refreshingFilters)
            return;

        _refreshingFilters = true;
        try
        {
            RefreshSubtypeOptions(SelectedPaymentSubtype?.Value);
        }
        finally
        {
            _refreshingFilters = false;
        }
        ApplyFilters();
    }
    partial void OnSelectedPaymentSubtypeChanged(PaymentTypeFilter? value) => ApplyFilters();
    partial void OnSelectedSortChanged(string? value) => ApplyFilters();

    private void RefreshFilterOptions()
    {
        string? received = SelectedReceivedYear;
        string? baseYear = SelectedBaseYear;
        string? type = SelectedPaymentType?.Value;
        string? subtype = SelectedPaymentSubtype?.Value;

        _refreshingFilters = true;
        try
        {
            ReceivedYearOptions = new[] { AllYears }.Concat(
                AllPayments.Select(p => p.ReceivedDate.Substring(0, 4))
                    .Distinct().OrderByDescending(y => y)).ToList();

            BaseYearOptions = new[] { AllYears }.Concat(
                AllPayments.Select(p => p.BaseYear).Distinct()
                    .OrderByDescending(y => y)
                    .Select(y => y.ToString(CultureInfo.InvariantCulture))).ToList();

            PaymentTypeOptions = new[] { AllTypes }.Concat(
                AllPayments.Select(p => p.PaymentType)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                    .Select(t => new PaymentTypeFilter(t, t))).ToList();

            SelectedReceivedYear = received != null &&
                ReceivedYearOptions.Contains(received) ? received : AllYears;
            SelectedBaseYear = baseYear != null &&
                BaseYearOptions.Contains(baseYear) ? baseYear : AllYears;
            SelectedPaymentType = PaymentTypeOptions.FirstOrDefault(
                t => string.Equals(t.Value, type, StringComparison.OrdinalIgnoreCase))
                ?? AllTypes;
            RefreshSubtypeOptions(subtype);
        }
        finally
        {
            _refreshingFilters = false;
        }

        ApplyFilters();
    }

    // Subtype choices follow the selected category, using only the current
    // profile's records. An incompatible selection is automatically cleared.
    private void RefreshSubtypeOptions(string? previousSubtype)
    {
        string? type = SelectedPaymentType?.Value;
        PaymentSubtypeOptions = new[] { AllSubtypes }.Concat(
            AllPayments.Where(p => type == null || p.PaymentType == type)
                .Select(p => p.PaymentSubtype)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .Select(s => new PaymentTypeFilter(s, s))).ToList();

        SelectedPaymentSubtype = PaymentSubtypeOptions.FirstOrDefault(
            s => string.Equals(s.Value, previousSubtype, StringComparison.OrdinalIgnoreCase))
            ?? AllSubtypes;
    }

    private void RefreshReportOptions()
    {
        string currentYear = CurrentYear.ToString(CultureInfo.InvariantCulture);
        string? selectedYear = SelectedReportYear;

        _refreshingReport = true;
        try
        {
            ReportYearOptions = new[] { AllYears }.Concat(
                AllPayments.Select(p => p.ReceivedDate.Substring(0, 4))
                    .Distinct()
                    .OrderByDescending(year => year))
                .ToList();

            if (selectedYear != null && ReportYearOptions.Contains(selectedYear))
            {
                SelectedReportYear = selectedYear;
            }
            else if (ReportYearOptions.Contains(currentYear))
            {
                SelectedReportYear = currentYear;
            }
            else
            {
                SelectedReportYear = AllYears;
            }
        }
        finally
        {
            _refreshingReport = false;
        }

        RefreshReport();
    }

    private void RefreshReport()
    {
        if (_refreshingReport || !IsSessionValid())
            return;

        IEnumerable<PaymentRow> matching = AllPayments;
        string selectedYear = SelectedReportYear ?? AllYears;

        if (selectedYear != AllYears)
        {
            matching = matching.Where(payment =>
                payment.ReceivedDate.StartsWith(
                    selectedYear + "-", StringComparison.Ordinal));
        }

        var payments = matching
            .OrderByDescending(payment => payment.ReceivedDate)
            .ThenByDescending(payment => payment.RecordId)
            .ToList();

        decimal total = payments.Sum(payment => payment.NumericAmount);

        ReportPeriodLabel = selectedYear == AllYears
            ? "All received payments"
            : $"Payments received in {selectedYear}";

        ReportPayments = payments;
        ReportRecordCount = payments.Count;
        ReportTotal = FormatCurrency(total);
        ReportAverage = payments.Count == 0
            ? FormatCurrency(0)
            : FormatCurrency(total / payments.Count);
        ReportLargestPayment = payments.Count == 0
            ? FormatCurrency(0)
            : FormatCurrency(payments.Max(payment => payment.NumericAmount));

        ReportTypeRows = BuildReportBreakdown(payments, p => p.PaymentType);
        // Use the already year-filtered payments and group independently within
        // each category. Identical subtype names in different categories remain separate.
        ReportBenefitSubtypeRows = BuildReportBreakdown(
            payments.Where(p => p.PaymentType == PaymentRecord.Benefit),
            p => p.PaymentSubtype);
        ReportRefundSubtypeRows = BuildReportBreakdown(
            payments.Where(p => p.PaymentType == PaymentRecord.Refund),
            p => p.PaymentSubtype);
        ReportUnclassifiedSubtypeRows = BuildReportBreakdown(
            payments.Where(p => p.PaymentType == PaymentRecord.Unclassified),
            p => p.PaymentSubtype);

        AnnualReportRows = AllPayments
            .GroupBy(payment => payment.ReceivedDate.Substring(0, 4))
            .OrderByDescending(group => group.Key)
            .Select(group => new AnnualReportRow(
                group.Key,
                group.Count(),
                FormatCurrency(group.Sum(payment => payment.NumericAmount))))
            .ToList();

        // Like the annual summary, this comparison spans all received years,
        // independently of the selected year used for the detailed report.
        var years = AllPayments
            .GroupBy(p => p.ReceivedDate.Substring(0, 4))
            .OrderBy(group => group.Key)
            .Select(group => new
            {
                Year = group.Key,
                Benefits = group.Where(p => p.PaymentType == PaymentRecord.Benefit)
                    .Sum(p => p.NumericAmount),
                Refunds = group.Where(p => p.PaymentType == PaymentRecord.Refund)
                    .Sum(p => p.NumericAmount)
            }).ToList();

        decimal comparisonMaximum = years.Count == 0 ? 0 : years.Max(y =>
            Math.Max(Math.Abs(y.Benefits), Math.Abs(y.Refunds)));
        AnnualComparisonRows = years.Select(y => new AnnualComparisonRow(
            y.Year, FormatCurrency(y.Benefits), FormatCurrency(y.Refunds),
            comparisonMaximum == 0 ? 0 : (double)(Math.Abs(y.Benefits) / comparisonMaximum * 100m),
            comparisonMaximum == 0 ? 0 : (double)(Math.Abs(y.Refunds) / comparisonMaximum * 100m)))
            .ToList();
    }

    private static IReadOnlyList<PaymentTypeReportRow> BuildReportBreakdown(
        IEnumerable<PaymentRow> payments, Func<PaymentRow, string> groupKey)
    {
        var typeGroups = payments
            .GroupBy(
                groupKey,
                StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                PaymentType = group.Key,
                Count = group.Count(),
                Total = group.Sum(payment => payment.NumericAmount)
            })
            .OrderByDescending(group => group.Total)
            .ThenBy(group => group.PaymentType, StringComparer.OrdinalIgnoreCase)
            .ToList();

        decimal largestTypeTotal = typeGroups.Count == 0
            ? 0
            : typeGroups.Max(group => Math.Abs(group.Total));

        return typeGroups
            .Select(group => new PaymentTypeReportRow(
                group.PaymentType,
                group.Count,
                group.Count == 1
                    ? "1 record"
                    : $"{group.Count} records",
                FormatCurrency(group.Total),
                largestTypeTotal == 0
                    ? 0
                    : (double)(Math.Abs(group.Total) / largestTypeTotal * 100m)))
            .ToList();

    }

    private void ApplyFilters()
    {
        if (_refreshingFilters || !IsSessionValid())
            return;

        IEnumerable<PaymentRow> matching = AllPayments;
        string search = SearchText?.Trim() ?? string.Empty;

        if (search.Length > 0)
        {
            matching = matching.Where(p =>
                p.PaymentType.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                p.PaymentSubtype.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                p.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                p.ReceivedDate.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                p.BaseYear.ToString(CultureInfo.InvariantCulture).Contains(search) ||
                p.Amount.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                p.NumericAmount.ToString("0.00", CurrencyCulture).Contains(search));
        }

        if (SelectedReceivedYear is string received && received != AllYears)
            matching = matching.Where(p => p.ReceivedDate.StartsWith(
                received + "-", StringComparison.Ordinal));

        if (SelectedBaseYear is string year && year != AllYears)
            matching = matching.Where(p =>
                p.BaseYear.ToString(CultureInfo.InvariantCulture) == year);

        if (SelectedPaymentType?.Value is string type)
            matching = matching.Where(p => string.Equals(
                p.PaymentType, type, StringComparison.OrdinalIgnoreCase));

        if (SelectedPaymentSubtype?.Value is string subtype)
            matching = matching.Where(p => string.Equals(
                p.PaymentSubtype, subtype, StringComparison.OrdinalIgnoreCase));

        IOrderedEnumerable<PaymentRow> ordered = SelectedSort switch
        {
            "Oldest first" => matching.OrderBy(p => p.ReceivedDate),
            "Highest amount" => matching.OrderByDescending(p => p.NumericAmount)
                .ThenByDescending(p => p.ReceivedDate),
            "Lowest amount" => matching.OrderBy(p => p.NumericAmount)
                .ThenByDescending(p => p.ReceivedDate),
            "Base year (newest)" => matching.OrderByDescending(p => p.BaseYear)
                .ThenByDescending(p => p.ReceivedDate),
            "Base year (oldest)" => matching.OrderBy(p => p.BaseYear)
                .ThenByDescending(p => p.ReceivedDate),
            "Payment type (A-Z)" => matching.OrderBy(
                p => p.PaymentType, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.PaymentSubtype, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(p => p.ReceivedDate),
            "Subtype (A-Z)" => matching.OrderBy(
                p => p.PaymentSubtype, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(p => p.ReceivedDate),
            _ => matching.OrderByDescending(p => p.ReceivedDate)
        };

        var rows = ordered.ThenByDescending(p => p.RecordId).ToList();
        FilteredPayments = rows;
        FilteredRecordCount = rows.Count;
        FilteredTotal = FormatCurrency(rows.Sum(p => p.NumericAmount));
        FilterSummary = $"Showing {rows.Count} of {AllPayments.Count} records";
    }

    [RelayCommand]
    private void ClearFilters()
    {
        if (!RequireSession())
            return;

        _refreshingFilters = true;
        try
        {
            SearchText = string.Empty;
            SelectedReceivedYear = AllYears;
            SelectedBaseYear = AllYears;
            SelectedPaymentType = PaymentTypeOptions[0];
            RefreshSubtypeOptions(null);
            SelectedSort = DefaultSort;
        }
        finally
        {
            _refreshingFilters = false;
        }

        ApplyFilters();
    }

    // Navigation
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboardVisible))]
    [NotifyPropertyChangedFor(nameof(IsRecordsVisible))]
    [NotifyPropertyChangedFor(nameof(IsAddPaymentVisible))]
    [NotifyPropertyChangedFor(nameof(IsDeletePaymentVisible))]
    [NotifyPropertyChangedFor(nameof(IsDuplicateConfirmationVisible))]
    [NotifyPropertyChangedFor(nameof(IsReportsVisible))]
    [NotifyPropertyChangedFor(nameof(IsSettingsVisible))]
    [NotifyPropertyChangedFor(nameof(IsCsvImportVisible))]
    [NotifyPropertyChangedFor(nameof(IsCsvExportVisible))]
    [NotifyPropertyChangedFor(nameof(IsDeleteAccountVisible))]
    private string _currentPage = "Dashboard";

    public bool IsDashboardVisible => CurrentPage == "Dashboard";
    public bool IsRecordsVisible => CurrentPage == "PaymentRecords";
    public bool IsAddPaymentVisible => CurrentPage == "AddPayment";
    public bool IsDeletePaymentVisible => CurrentPage == "DeletePayment";
    public bool IsDuplicateConfirmationVisible => CurrentPage == "ConfirmDuplicatePayment";
    public bool IsReportsVisible => CurrentPage == "Reports";
    public bool IsSettingsVisible => CurrentPage == "Settings";
    public bool IsCsvImportVisible => CurrentPage == "CsvImport";
    public bool IsCsvExportVisible => CurrentPage == "CsvExport";
    public bool IsDeleteAccountVisible => CurrentPage == "DeleteAccount";

    // Shared add/edit form
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    [NotifyPropertyChangedFor(nameof(IsAdding))]
    [NotifyPropertyChangedFor(nameof(FormTitle))]
    [NotifyPropertyChangedFor(nameof(SaveButtonText))]
    private long? _editingRecordId;

    public bool IsEditing => EditingRecordId.HasValue;
    public bool IsAdding => !IsEditing;
    public string FormTitle => IsEditing ? "Edit Payment" : "Add Payment";
    public string SaveButtonText => IsEditing ? "Save Changes" : "Save Payment";

    private bool _syncingReceivedDate;

    [ObservableProperty]
    private DateTimeOffset? _receivedDate = DateTimeOffset.Now;

    [ObservableProperty]
    private string _receivedDateText =
        DateTime.Today.ToString(
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);

    partial void OnReceivedDateChanged(DateTimeOffset? value)
    {
        if (_syncingReceivedDate)
            return;

        _syncingReceivedDate = true;

        ReceivedDateText = value.HasValue
            ? value.Value.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture)
            : string.Empty;

        _syncingReceivedDate = false;
    }

    partial void OnReceivedDateTextChanged(string value)
    {
        if (_syncingReceivedDate)
            return;

        if (!DateOnly.TryParseExact(
            value?.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly manualDate))
        {
            return;
        }

        _syncingReceivedDate = true;

        ReceivedDate = new DateTimeOffset(
            manualDate.ToDateTime(TimeOnly.MinValue));

        _syncingReceivedDate = false;
    }

    [ObservableProperty]
    private string _baseYear = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubtypeLabel))]
    [NotifyPropertyChangedFor(nameof(SubtypePlaceholder))]
    private string? _paymentType;

    public IReadOnlyList<string> FormPaymentTypes { get; } =
        new[] { PaymentRecord.Benefit, PaymentRecord.Refund };

    public string SubtypeLabel => PaymentType switch
    {
        PaymentRecord.Benefit => "Benefit Type *",
        PaymentRecord.Refund => "Refund Type *",
        _ => "Payment Subtype *"
    };

    public string SubtypePlaceholder => PaymentType switch
    {
        PaymentRecord.Benefit => "e.g. OTB, GST/HST Credit",
        PaymentRecord.Refund => "e.g. Income Tax Refund",
        _ => "Enter a payment subtype"
    };

    [ObservableProperty]
    private string _paymentSubtype = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubtypeSuggestions))]
    private IReadOnlyList<SubtypeSuggestion> _subtypeSuggestions =
        Array.Empty<SubtypeSuggestion>();

    public bool HasSubtypeSuggestions => SubtypeSuggestions.Count > 0;

    partial void OnPaymentTypeChanged(string? value) => RefreshSubtypeSuggestions();
    partial void OnPaymentSubtypeChanged(string value) => RefreshSubtypeSuggestions();

    private void RefreshSubtypeSuggestions()
    {
        // AllPayments is scoped to the currently unlocked profile and is
        // refreshed after every successful database change.
        if (!IsSessionValid() || !PaymentRecord.IsValidPaymentType(PaymentType))
        {
            SubtypeSuggestions = Array.Empty<SubtypeSuggestion>();
            return;
        }

        string query = PaymentSubtype?.Trim() ?? string.Empty;
        var previousNames = AllPayments
            .Where(p => p.PaymentType == PaymentType)
            .Select(p => p.PaymentSubtype.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Once an exact name is entered or selected, hide the list. The text
        // field stays freely editable, so a previously unseen name is valid.
        if (previousNames.Any(name => string.Equals(name, query, StringComparison.Ordinal)))
        {
            SubtypeSuggestions = Array.Empty<SubtypeSuggestion>();
            return;
        }

        SubtypeSuggestions = previousNames
            .Where(name => name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(name => name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .Take(6)
            .Select(name => new SubtypeSuggestion(name, new RelayCommand(() => SelectSubtype(name))))
            .ToList();
    }

    private void SelectSubtype(string name)
    {
        if (IsSessionValid() && IsAddPaymentVisible)
            PaymentSubtype = name;
    }

    [ObservableProperty]
    private bool _isReviewingClassification;

    [ObservableProperty]
    private string _amount = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    // The warning page retains an exact snapshot of the validated payment.
    private PaymentRecord? _pendingDuplicatePayment;

    [ObservableProperty]
    private string _duplicatePaymentDetails = string.Empty;

    // Delete confirmation
    private long? _pendingDeleteRecordId;

    [ObservableProperty]
    private string _deletePaymentDetails = string.Empty;

    public DashboardViewModel(
        User user,
        UserRepository userRepository,
        PaymentRepository paymentRepository,
        SessionService sessionService,
        Action lockProfile,
        Action profileUpdated,
        Action<string> returnToUnlock,
        AppSettingsService? settings = null)
    {
        _userId = user.UserId;
        _userRepository = userRepository;
        _paymentRepository = paymentRepository;
        _sessionService = sessionService;
        _lockProfile = lockProfile;
        _profileUpdated = profileUpdated;
        _returnToUnlock = returnToUnlock;
        _settings = settings ?? new AppSettingsService();
        LoadPreferences();

        FullName = user.FullName;
        Age = user.Age is int age
            ? $"{age} years old"
            : string.Empty;

        LoadProfileForm(user);
        RefreshPayments();
    }

    private bool IsSessionValid()
    {
        return _sessionService.IsAuthenticated &&
               _sessionService.CurrentUserId == _userId;
    }

    private bool RequireSession()
    {
        if (IsSessionValid())
            return true;

        StatusMessage = "Please unlock your profile again.";
        return false;
    }

    // Load records and update all dashboard totals
    private void RefreshPayments()
    {
        if (!IsSessionValid())
            throw new InvalidOperationException("Authentication is required.");

        var records = _paymentRepository
            .GetPaymentsByUser(_userId)
            .OrderByDescending(p => p.ReceivedDate)
            .ThenByDescending(p => p.RecordId)
            .ToList();

        TotalRecords = records.Count;
        LifetimeTotal = FormatCurrency(records.Sum(p => p.Amount));
        LifetimeBenefitTotal = FormatCurrency(records
            .Where(p => p.PaymentType == PaymentRecord.Benefit).Sum(p => p.Amount));
        LifetimeRefundTotal = FormatCurrency(records
            .Where(p => p.PaymentType == PaymentRecord.Refund).Sum(p => p.Amount));
        var unclassified = records.Where(p => p.PaymentType == PaymentRecord.Unclassified).ToList();
        UnclassifiedCount = unclassified.Count;
        UnclassifiedTotal = FormatCurrency(unclassified.Sum(p => p.Amount));
        CurrentYearTotal = FormatCurrency(records
            .Where(p => p.ReceivedDate.Year == CurrentYear)
            .Sum(p => p.Amount));

        AllPayments = records.Select(CreatePaymentRow).ToList();
        RefreshSubtypeSuggestions();
        RecentPayments = AllPayments.Take(5).ToList();
        RefreshFilterOptions();
        RefreshReportOptions();

        var annualTotals = Enumerable.Range(CurrentYear - 4, 5)
            .Select(year => new
            {
                Year = year,
                Amount = records
                    .Where(p => p.ReceivedDate.Year == year)
                    .Sum(p => p.Amount)
            })
            .ToList();

        decimal maximum = annualTotals.Max(p => Math.Abs(p.Amount));

        AnnualPayments = annualTotals.Select(p => new AnnualPaymentRow(
            p.Year,
            FormatCurrency(p.Amount),
            maximum == 0
                ? 0
                : (double)(Math.Abs(p.Amount) / maximum * 100m)))
            .ToList();
    }

    private void ResetForm()
    {
        ClearCsvPreview();
        _pendingDuplicatePayment = null;
        DuplicatePaymentDetails = string.Empty;
        EditingRecordId = null;
        ReceivedDate = DateTimeOffset.Now;
        BaseYear = string.Empty;
        PaymentType = null;
        PaymentSubtype = string.Empty;
        IsReviewingClassification = false;
        Amount = string.Empty;
        Description = string.Empty;
        StatusMessage = string.Empty;
    }

    private void ResetDeleteConfirmation()
    {
        _pendingDeleteRecordId = null;
        DeletePaymentDetails = string.Empty;
    }

    [RelayCommand]
    private void ShowDashboard()
    {
        ResetForm();
        ResetDeleteConfirmation();
        CurrentPage = "Dashboard";
    }

    [RelayCommand]
    private void ShowPaymentRecords()
    {
        ResetForm();
        ResetDeleteConfirmation();
        CurrentPage = "PaymentRecords";
    }

    [RelayCommand]
    private void ReviewUnclassified()
    {
        if (!RequireSession())
            return;

        ShowPaymentRecords();
        ClearFilters();
        SelectedPaymentType = PaymentTypeOptions.FirstOrDefault(
            t => t.Value == PaymentRecord.Unclassified) ?? AllTypes;
    }

    [RelayCommand]
    private void ShowReports()
    {
        if (!RequireSession())
            return;

        ResetForm();
        ResetDeleteConfirmation();
        RefreshReport();
        CurrentPage = "Reports";
    }

    [RelayCommand]
    private void ShowSettings()
    {
        if (!RequireSession())
            return;

        try
        {
            var user = _userRepository.GetUserById(_userId);

            if (user == null)
            {
                _returnToUnlock("User profile no longer exists.");
                return;
            }

            ResetForm();
            ResetDeleteConfirmation();
            LoadProfileForm(user);
            LoadPreferences();
            CurrentPage = "Settings";
        }
        catch (Exception)
        {
            ProfileStatusMessage = "Unable to load your profile.";
        }
    }

    private void LoadProfileForm(User user)
    {
        ProfileUsername = user.Username;
        ProfileFirstName = user.FirstName;
        ProfileLastName = user.LastName;
        ProfileDateOfBirth = new DateTimeOffset(
            user.DateOfBirth.ToDateTime(TimeOnly.MinValue));
        ClearProfilePinFields();
        ProfileStatusMessage = string.Empty;
    }

    private void ClearProfilePinFields()
    {
        CurrentPin = string.Empty;
        ProfileNewPin = string.Empty;
        ProfileConfirmPin = string.Empty;
    }

    [RelayCommand]
    private void SaveProfile()
    {
        ProfileStatusMessage = string.Empty;

        if (!RequireSession() || !IsSettingsVisible)
            return;

        if (string.IsNullOrWhiteSpace(ProfileUsername) ||
            string.IsNullOrWhiteSpace(ProfileFirstName) ||
            string.IsNullOrWhiteSpace(ProfileLastName))
        {
            ProfileStatusMessage = "Please complete all name fields.";
            return;
        }

        if (!ProfileDateOfBirth.HasValue ||
            ProfileDateOfBirth.Value.Date > DateTime.Today)
        {
            ProfileStatusMessage = "Please select a valid date of birth.";
            return;
        }

        var updatedUser = new User
        {
            UserId = _userId,
            Username = ProfileUsername.Trim(),
            FirstName = ProfileFirstName.Trim(),
            LastName = ProfileLastName.Trim(),
            DateOfBirth = DateOnly.FromDateTime(
                ProfileDateOfBirth.Value.Date)
        };

        try
        {
            if (!_userRepository.UpdateUser(updatedUser))
            {
                ProfileStatusMessage = "User profile no longer exists.";
                return;
            }

            if (_sessionService.CurrentUser is User currentUser)
            {
                currentUser.Username = updatedUser.Username;
                currentUser.FirstName = updatedUser.FirstName;
                currentUser.LastName = updatedUser.LastName;
                currentUser.DateOfBirth = updatedUser.DateOfBirth;
            }

            ProfileUsername = updatedUser.Username;
            ProfileFirstName = updatedUser.FirstName;
            ProfileLastName = updatedUser.LastName;

            FullName = updatedUser.FullName;
            Age = updatedUser.Age is int age
                ? $"{age} years old"
                : string.Empty;

            _profileUpdated();
            ProfileStatusMessage = "Profile updated successfully.";
        }
        catch (SqliteException ex)
            when (ex.SqliteExtendedErrorCode == 2067)
        {
            ProfileStatusMessage = "Username already exists.";
        }
        catch (ArgumentException ex)
        {
            ProfileStatusMessage = ex.Message;
        }
        catch (Exception)
        {
            ProfileStatusMessage = "Unable to update the profile.";
        }
    }

    [RelayCommand]
    private void ChangePin()
    {
        ProfileStatusMessage = string.Empty;

        if (!RequireSession() || !IsSettingsVisible)
            return;

        try
        {
            var result = _authenticationService.ChangePin(
                _userRepository,
                _sessionService,
                CurrentPin,
                ProfileNewPin,
                ProfileConfirmPin);

            ClearProfilePinFields();

            if (result.Success || !_sessionService.IsAuthenticated)
            {
                _returnToUnlock(result.Message);
                return;
            }

            ProfileStatusMessage = result.Message;
        }
        catch (Exception)
        {
            ClearProfilePinFields();

            if (!_sessionService.IsAuthenticated)
            {
                _returnToUnlock(
                    "Unable to change the PIN. Please unlock your profile again.");
                return;
            }

            ProfileStatusMessage = "Unable to change the PIN.";
        }
    }

    [RelayCommand]
    private void ShowDeleteAccount()
    {
        if (!RequireSession() || !IsSettingsVisible)
            return;

        ClearDeleteAccountForm();
        CurrentPage = "DeleteAccount";
    }

    [RelayCommand]
    private void CancelDeleteAccount()
    {
        ClearDeleteAccountForm();
        CurrentPage = "Settings";
    }

    private void ClearDeleteAccountForm()
    {
        DeleteAccountPin = string.Empty;
        DeleteAccountConfirmation = string.Empty;
        DeleteAccountStatusMessage = string.Empty;
    }

    [RelayCommand]
    private void ConfirmDeleteAccount()
    {
        DeleteAccountStatusMessage = string.Empty;

        if (!RequireSession() || !IsDeleteAccountVisible)
            return;

        if (!string.Equals(
            DeleteAccountConfirmation.Trim(),
            "DELETE",
            StringComparison.Ordinal))
        {
            DeleteAccountStatusMessage =
                "Type DELETE exactly to confirm account deletion.";
            return;
        }

        if (!_authenticationService.IsValidPin(DeleteAccountPin))
        {
            DeleteAccountStatusMessage =
                "Please enter your current six-digit PIN.";
            return;
        }

        try
        {
            // Re-authenticate immediately before the destructive action.
            var authentication =
                _authenticationService.UnlockProfile(
                    _userRepository,
                    _sessionService,
                    _userId,
                    DeleteAccountPin);

            DeleteAccountPin = string.Empty;

            if (!authentication.Success)
            {
                _returnToUnlock(authentication.Message);
                return;
            }

            if (!_userRepository.DeleteUser(_userId))
            {
                DeleteAccountStatusMessage =
                    "The account no longer exists.";
                return;
            }

            // Refresh the profile picker before ending the deleted session.
            try
            {
                _profileUpdated();
            }
            catch
            {
                // Deletion already succeeded. The picker will refresh
                // the next time the application starts.
            }

            _authenticationService.LockProfile(
                _sessionService);

            ClearDeleteAccountForm();

            _returnToUnlock(
                "Account and all related payment records were deleted successfully.");
        }
        catch (Exception)
        {
            DeleteAccountPin = string.Empty;
            DeleteAccountStatusMessage =
                "Unable to delete the account. No additional changes were made.";
        }
    }

    [RelayCommand]
    private void ShowAddPayment()
    {
        if (!RequireSession())
            return;

        ResetForm();
        ResetDeleteConfirmation();
        CurrentPage = "AddPayment";
    }

    [RelayCommand]
    private void ClearPaymentForm()
    {
        if (IsAdding)
            ResetForm();
    }

    // Open the form with the selected record's original values.
    private void EditPayment(long recordId)
    {
        if (!RequireSession())
            return;

        try
        {
            var payment = _paymentRepository.GetPaymentById(recordId, _userId);

            if (payment == null)
            {
                FinishChange("Payment record no longer exists.");
                return;
            }

            ResetForm();
            ResetDeleteConfirmation();

            EditingRecordId = payment.RecordId;
            ReceivedDate = new DateTimeOffset(
                payment.ReceivedDate.ToDateTime(TimeOnly.MinValue));
            BaseYear = payment.BaseYear.ToString(CultureInfo.InvariantCulture);
            IsReviewingClassification = payment.PaymentType == PaymentRecord.Unclassified;
            PaymentType = PaymentRecord.IsValidPaymentType(payment.PaymentType)
                ? payment.PaymentType : null;
            PaymentSubtype = payment.PaymentSubtype;
            Amount = payment.Amount.ToString("0.00", CurrencyCulture);
            Description = payment.Description ?? string.Empty;

            CurrentPage = "AddPayment";
        }
        catch (Exception)
        {
            StatusMessage = "Unable to load the payment for editing.";
        }
    }

    // Validate and save either a new or an existing payment.
    [RelayCommand]
    private void SavePayment()
    {
        StatusMessage = string.Empty;

        if (!RequireSession() || !IsAddPaymentVisible)
            return;

        if (!DateOnly.TryParseExact(
            ReceivedDateText?.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly receivedDate) ||
            receivedDate > DateOnly.FromDateTime(DateTime.Today))
        {
            StatusMessage =
                "Enter a valid received date using YYYY-MM-DD.";
            return;
        }

        if (!int.TryParse(BaseYear, out int baseYear) ||
            baseYear < 1867 || baseYear > 2200)
        {
            StatusMessage = "Base year must be between 1867 and 2200.";
            return;
        }

        if (!PaymentRecord.IsValidPaymentType(PaymentType))
        {
            StatusMessage = "Please select Benefit or Refund.";
            return;
        }

        if (string.IsNullOrWhiteSpace(PaymentSubtype))
        {
            StatusMessage = "Please enter the benefit or refund type.";
            return;
        }

        if (!decimal.TryParse(
            Amount,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CurrencyCulture,
            out decimal paymentAmount))
        {
            StatusMessage = "Please enter a valid amount, such as 1250.50.";
            return;
        }

        if (paymentAmount != decimal.Round(paymentAmount, 2))
        {
            StatusMessage = "Amount cannot contain more than two decimal places.";
            return;
        }

        // SQLite stores amounts as signed 64-bit integer cents.
        if (paymentAmount < long.MinValue / 100m ||
            paymentAmount > long.MaxValue / 100m)
        {
            StatusMessage = "The amount is outside the supported range.";
            return;
        }

        var payment = new PaymentRecord
        {
            RecordId = EditingRecordId ?? 0,
            UserId = _userId,
            ReceivedDate = receivedDate,
            BaseYear = baseYear,
            PaymentType = PaymentType!,
            PaymentSubtype = PaymentSubtype.Trim(),
            Description = string.IsNullOrWhiteSpace(Description)
                ? null
                : Description.Trim(),
            Amount = paymentAmount
        };

        try
        {
            var duplicates = _paymentRepository.FindDuplicatePayments(payment);
            if (duplicates.Count > 0)
            {
                var existing = duplicates[0];
                _pendingDuplicatePayment = payment;
                DuplicatePaymentDetails =
                    $"{duplicates.Count} matching payment{(duplicates.Count == 1 ? string.Empty : "s")} already recorded.\n\n" +
                    $"Received: {existing.ReceivedDate:yyyy-MM-dd}\n" +
                    $"Base year: {existing.BaseYear}\n" +
                    $"Payment type: {existing.PaymentType}\n" +
                    $"Subtype: {existing.PaymentSubtype}\n" +
                    $"Amount: {FormatCurrency(existing.Amount)}";
                CurrentPage = "ConfirmDuplicatePayment";
                return;
            }
        }
        catch (Exception)
        {
            StatusMessage = "Unable to check for duplicate payments. Please try again.";
            return;
        }

        PersistPayment(payment);
    }

    [RelayCommand]
    private void CancelDuplicatePayment()
    {
        if (!RequireSession() || !IsDuplicateConfirmationVisible)
            return;

        _pendingDuplicatePayment = null;
        DuplicatePaymentDetails = string.Empty;
        StatusMessage = string.Empty;
        CurrentPage = "AddPayment";
    }

    [RelayCommand]
    private void ConfirmDuplicatePayment()
    {
        if (!RequireSession() || !IsDuplicateConfirmationVisible ||
            _pendingDuplicatePayment is not PaymentRecord payment || payment.UserId != _userId)
            return;

        _pendingDuplicatePayment = null;
        DuplicatePaymentDetails = string.Empty;
        CurrentPage = "AddPayment";
        PersistPayment(payment);
    }

    private void PersistPayment(PaymentRecord payment)
    {
        bool editing = payment.RecordId > 0;

        try
        {
            if (editing)
            {
                if (!_paymentRepository.UpdatePayment(payment))
                {
                    StatusMessage = "Payment record no longer exists. Cancel and reload the records.";
                    return;
                }
            }
            else
            {
                _paymentRepository.AddPayment(payment);
            }
        }
        catch (ArgumentException ex)
        {
            StatusMessage = ex.Message;
            return;
        }
        catch (Exception)
        {
            StatusMessage = editing
                ? "Unable to update the payment."
                : "Unable to save the payment.";
            return;
        }

        FinishChange(editing
            ? "Payment updated successfully."
            : "Payment saved successfully.");
    }

    // Prepare the confirmation page; do not delete yet.
    private void RequestDeletePayment(long recordId)
    {
        if (!RequireSession())
            return;

        try
        {
            var payment = _paymentRepository.GetPaymentById(recordId, _userId);

            if (payment == null)
            {
                FinishChange("Payment record no longer exists.");
                return;
            }

            ResetForm();
            ResetDeleteConfirmation();

            _pendingDeleteRecordId = payment.RecordId;
            DeletePaymentDetails =
                $"{payment.PaymentType} / {payment.PaymentSubtype}\n" +
                $"Received: {payment.ReceivedDate:yyyy-MM-dd}\n" +
                $"Base year: {payment.BaseYear}\n" +
                $"Amount: {FormatCurrency(payment.Amount)}";

            CurrentPage = "DeletePayment";
        }
        catch (Exception)
        {
            StatusMessage = "Unable to load the payment for deletion.";
        }
    }

    [RelayCommand]
    private void ConfirmDeletePayment()
    {
        StatusMessage = string.Empty;

        if (!RequireSession() || !IsDeletePaymentVisible ||
            !_pendingDeleteRecordId.HasValue)
            return;

        try
        {
            bool deleted = _paymentRepository.DeletePayment(
                _pendingDeleteRecordId.Value, _userId);

            FinishChange(deleted
                ? "Payment deleted successfully."
                : "Payment record no longer exists.");
        }
        catch (Exception)
        {
            StatusMessage = "Unable to delete the payment.";
        }
    }

    // Return to the records page and reload after a database change.
    private void FinishChange(string message)
    {
        ShowPaymentRecords();

        try
        {
            RefreshPayments();
            StatusMessage = message;
        }
        catch (Exception)
        {
            StatusMessage = message +
                " The records could not be refreshed. " +
                "Lock and unlock your profile to reload them.";
        }
    }

    [RelayCommand]
    private void LockProfile()
    {
        ResetForm();
        ResetDeleteConfirmation();
        ClearProfilePinFields();
        ClearDeleteAccountForm();
        _lockProfile();
    }

    // Each displayed row has commands tied to its own record ID.
    private PaymentRow CreatePaymentRow(PaymentRecord payment)
    {
        long recordId = payment.RecordId;

        return new PaymentRow(
            recordId,
            payment.ReceivedDate.ToString(
                "yyyy-MM-dd", CultureInfo.InvariantCulture),
            payment.BaseYear,
            payment.PaymentType,
            payment.PaymentSubtype,
            payment.Description ?? string.Empty,
            FormatCurrency(payment.Amount),
            payment.Amount,
            new RelayCommand(() => EditPayment(recordId)),
            new RelayCommand(() => RequestDeletePayment(recordId)));
    }

    private static string FormatCurrency(decimal amount)
    {
        return amount.ToString("C2", CurrencyCulture);
    }
}

public sealed record PaymentRow(
    long RecordId,
    string ReceivedDate,
    int BaseYear,
    string PaymentType,
    string PaymentSubtype,
    string Description,
    string Amount,
    decimal NumericAmount,
    IRelayCommand EditCommand,
    IRelayCommand DeleteCommand);

public sealed record AnnualPaymentRow(
    int Year,
    string Amount,
    double Percentage);

public sealed record PaymentTypeFilter(string Label, string? Value);

public sealed record PaymentTypeReportRow(
    string PaymentType,
    int RecordCount,
    string RecordLabel,
    string Total,
    double Percentage);

public sealed record AnnualReportRow(
    string ReceivedYear,
    int RecordCount,
    string Total);

public sealed record AnnualComparisonRow(
    string Year,
    string BenefitTotal,
    string RefundTotal,
    double BenefitPercentage,
    double RefundPercentage);

public sealed record SubtypeSuggestion(string Name, IRelayCommand SelectCommand);
