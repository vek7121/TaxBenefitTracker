using System;
using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TaxBenefitTracker.Services;
using TaxBenefitTracker.ViewModels;

namespace TaxBenefitTracker.Views;

public partial class DashboardView : UserControl
{
    private bool _pickerBusy;
    private static readonly FilePickerFileType CsvFileType = new("CSV files")
    {
        Patterns = new[] { "*.csv" }
    };

    public DashboardView()
    {
        InitializeComponent();
    }

    private bool IsCurrent(MainViewModel main, DashboardViewModel dashboard) =>
        TopLevel.GetTopLevel(this) is MainWindow window && window.CheckSessionAfterPicker() &&
        main.IsAuthenticated && ReferenceEquals(main.Dashboard, dashboard);

    private async void ImportCsvClick(object? sender, RoutedEventArgs e)
    {
        if (_pickerBusy || DataContext is not DashboardViewModel vm || !vm.CanOpenCsvImport ||
            TopLevel.GetTopLevel(this) is not MainWindow window ||
            window.DataContext is not MainViewModel main) return;
        _pickerBusy = true;
        try
        {
            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import Payment Records",
                AllowMultiple = false,
                FileTypeFilter = new[] { CsvFileType }
            });
            if (files.Count == 0 || !IsCurrent(main, vm) || !vm.CanOpenCsvImport) return;
            using var stream = await files[0].OpenReadAsync();
            using var data = new MemoryStream();
            byte[] buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory())) > 0)
            {
                if (!IsCurrent(main, vm) || !vm.CanOpenCsvImport) return;
                if (data.Length + read > PaymentCsvService.MaximumBytes)
                    throw new FormatException("CSV exceeds the 10 MB limit.");
                data.Write(buffer, 0, read);
            }
            if (!IsCurrent(main, vm) || !vm.CanOpenCsvImport) return;
            string utf8 = new UTF8Encoding(false, true).GetString(data.ToArray()).TrimStart('\uFEFF');
            using var reader = new StringReader(utf8);
            vm.BeginCsvImport(reader);
        }
        catch (Exception)
        {
            if (IsCurrent(main, vm) && vm.CanOpenCsvImport)
                vm.StatusMessage = "Unable to open CSV. Choose a valid UTF-8 CSV file under 10 MB.";
        }
        finally { _pickerBusy = false; }
    }

    private async void ExportCsvClick(object? sender, RoutedEventArgs e)
    {
        if (_pickerBusy || DataContext is not DashboardViewModel vm || !vm.CanSaveCsvExport ||
            TopLevel.GetTopLevel(this) is not MainWindow window ||
            window.DataContext is not MainViewModel main) return;
        _pickerBusy = true;
        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Payment Records",
                SuggestedFileName = $"TaxBenefitTracker-{DateTime.Today:yyyy-MM-dd}.csv",
                DefaultExtension = "csv",
                FileTypeChoices = new[] { CsvFileType }
            });
            if (file == null || !IsCurrent(main, vm) || !vm.CanSaveCsvExport) return;
            if (!file.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Choose a .csv filename.");
            using var contents = new StringWriter();
            contents.NewLine = "\r\n";
            int count = vm.WriteCsvExport(contents);
            using (var stream = await file.OpenWriteAsync())
            {
                // Do not write an old session's snapshot after a lock or profile change.
                if (!IsCurrent(main, vm) || !vm.CanSaveCsvExport) return;
                if (stream.CanSeek) { stream.Position = 0; stream.SetLength(0); }
                using var writer = new StreamWriter(stream, new UTF8Encoding(true));
                writer.Write(contents.ToString());
            }
            vm.FinishCsvExport(count);
        }
        catch (Exception)
        {
            if (IsCurrent(main, vm) && vm.CanSaveCsvExport)
                vm.StatusMessage = "Unable to export CSV. Check the file location and try again.";
        }
        finally { _pickerBusy = false; }
    }
}
