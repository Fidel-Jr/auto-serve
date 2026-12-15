using AutoServe.Services.System;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class SyncBackup
{
    [Inject] private ISyncBackupService SyncBackupService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private SyncStatusSummary? _status;
    private IReadOnlyList<SyncLogRow> _syncHistory = Array.Empty<SyncLogRow>();
    private IReadOnlyList<BackupLogRow> _backupHistory = Array.Empty<BackupLogRow>();
    private IReadOnlyList<TableComparisonRow> _tableComparisons = Array.Empty<TableComparisonRow>();
    private bool _isLoading = true;
    private bool _isSyncing;
    private bool _isBackingUp;
    private bool _isWorking => _isSyncing || _isBackingUp;
    private string? _message;
    private string? _error;
    private string _activeTab = "tables";
    private string _tableFilter = "All";
    private string _tableSearch = string.Empty;

    private IEnumerable<TableComparisonRow> FilteredTables => _tableComparisons
        .Where(t => _tableFilter == "All" || t.Status == _tableFilter)
        .Where(t => string.IsNullOrWhiteSpace(_tableSearch) ||
                    t.TableName.Contains(_tableSearch.Trim(), StringComparison.OrdinalIgnoreCase));

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task LoadAsync()
    {
        _isLoading = true;
        _error = null;
        try
        {
            _status = await SyncBackupService.GetStatusAsync();
            _syncHistory = await SyncBackupService.GetSyncHistoryAsync();
            _backupHistory = await SyncBackupService.GetBackupHistoryAsync();
            _tableComparisons = await SyncBackupService.GetTableComparisonAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task SyncNowAsync()
    {
        _isSyncing = true;
        _message = null;
        _error = null;
        try
        {
            var result = await SyncBackupService.SyncNowAsync();
            _message = result.Status == "Completed"
                ? $"Sync completed ({result.RecordsSynced} records)."
                : result.Notes;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private async Task CreateBackupAsync()
    {
        _isBackingUp = true;
        _message = null;
        _error = null;
        try
        {
            var result = await SyncBackupService.CreateBackupAsync();
            _message = $"Backup created: {result.FileName} ({FormatBytes(result.FileSizeBytes)}).";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isBackingUp = false;
        }
    }

    private async Task DownloadBackupAsync(string fileName)
    {
        _error = null;
        try
        {
            var bytes = await SyncBackupService.ReadBackupFileAsync(fileName);
            var base64 = Convert.ToBase64String(bytes);
            await JS.InvokeVoidAsync("autoServeDownloadFile", fileName, "application/json", base64);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}
