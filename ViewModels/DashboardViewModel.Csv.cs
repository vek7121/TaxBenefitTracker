using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.ViewModels;

public partial class DashboardViewModel
{
    private CsvImportPreview? _pendingImport;

    [ObservableProperty]
    private IReadOnlyList<CsvPreviewRow> _csvPreviewRows = Array.Empty<CsvPreviewRow>();
    [ObservableProperty]
    private string _csvPreviewSummary = string.Empty;
    [ObservableProperty]
    private string _csvPreviewLimit = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImportCsv))]
    private int _csvValidCount;
    [ObservableProperty]
    private bool _exportFilteredOnly;
    public bool CanImportCsv => CsvValidCount > 0;

    public bool CanOpenCsvImport => IsSessionValid() && IsRecordsVisible;
    public bool CanSaveCsvExport => IsSessionValid() && IsCsvExportVisible;

    public void BeginCsvImport(TextReader reader)
    {
        if (!CanOpenCsvImport) return;
        ClearCsvPreview();
        try
        {
            _pendingImport = PaymentCsvService.Preview(reader, _userId,
                _paymentRepository.GetPaymentsByUser(_userId),
                DateOnly.FromDateTime(DateTime.Today));
            CsvValidCount = _pendingImport.ValidPayments.Count;
            CsvPreviewSummary = $"{_pendingImport.Rows.Count} records · {CsvValidCount} ready · " +
                $"{_pendingImport.Duplicates} duplicates · {_pendingImport.Invalid} invalid";
            // Prioritize issues in the bounded preview; the full import selection is retained.
            CsvPreviewRows = _pendingImport.Rows.OrderBy(r => r.Result == "Ready" ? 1 : 0)
                .ThenBy(r => r.Line).Take(200).ToList();
            CsvPreviewLimit = _pendingImport.Rows.Count > 200
                ? "Showing the first 200 preview rows, with issues first. Counts include the entire file."
                : string.Empty;
            StatusMessage = string.Empty;
            CurrentPage = "CsvImport";
        }
        catch (Exception)
        {
            ClearCsvPreview();
            StatusMessage = "Unable to read the CSV. Check the header, dates, columns and quoting. No records were imported.";
        }
    }

    [RelayCommand]
    private void ConfirmCsvImport()
    {
        if (!RequireSession() || !IsCsvImportVisible || _pendingImport == null ||
            _pendingImport.ValidPayments.Count == 0) return;
        var preview = _pendingImport;
        try
        {
            int inserted = _paymentRepository.ImportUniquePayments(_userId, preview.ValidPayments);
            int skipped = preview.Duplicates + preview.ValidPayments.Count - inserted;
            FinishChange($"Imported {inserted} payment(s). Skipped {skipped} duplicate(s) and {preview.Invalid} invalid row(s).");
        }
        catch (Exception)
        {
            StatusMessage = "Import failed. No changes from this batch were saved.";
        }
    }

    private void ClearCsvPreview()
    {
        _pendingImport = null;
        CsvPreviewRows = Array.Empty<CsvPreviewRow>();
        CsvPreviewSummary = string.Empty;
        CsvPreviewLimit = string.Empty;
        CsvValidCount = 0;
    }

    [RelayCommand]
    private void ShowCsvExport()
    {
        if (!RequireSession() || !IsRecordsVisible) return;
        ExportFilteredOnly = false;
        StatusMessage = string.Empty;
        CurrentPage = "CsvExport";
    }

    public int WriteCsvExport(TextWriter writer)
    {
        if (!CanSaveCsvExport) throw new InvalidOperationException("Authentication is required.");
        var records = _paymentRepository.GetPaymentsByUser(_userId);
        if (ExportFilteredOnly)
        {
            var byId = records.ToDictionary(p => p.RecordId);
            records = FilteredPayments.Where(p => byId.ContainsKey(p.RecordId))
                .Select(p => byId[p.RecordId]).ToList();
        }
        PaymentCsvService.Write(writer, records);
        return records.Count;
    }

    public void FinishCsvExport(int count)
    {
        if (!CanSaveCsvExport) return;
        ShowPaymentRecords();
        StatusMessage = $"Exported {count} payment record(s).";
    }
}
