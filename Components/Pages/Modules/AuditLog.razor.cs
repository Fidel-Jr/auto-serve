using System.Text.Json;
using AutoServe.Services.Audit;

namespace AutoServe.Components.Pages.Modules;

public partial class AuditLog
{
    private const int PageSize = 20;

    private AuditLogContext? context;
    private AuditLogPage? result;
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private string tableFilter = string.Empty;
    private string actionFilter = string.Empty;
    private DateTime? fromDate;
    private DateTime? toDate;
    private DatePreset activePreset = DatePreset.All;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private readonly HashSet<int> expandedRowIds = new();

    private enum DatePreset
    {
        None,
        All,
        Today,
        Last7Days,
        Last30Days
    }

    private int? SelectedBranchId => int.TryParse(branchFilter, out var id) ? id : null;

    private bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(search) ||
        !string.IsNullOrWhiteSpace(branchFilter) ||
        !string.IsNullOrWhiteSpace(tableFilter) ||
        !string.IsNullOrWhiteSpace(actionFilter) ||
        fromDate.HasValue ||
        toDate.HasValue;

    private string BranchLabel
    {
        get
        {
            if (context is null)
            {
                return "All branches";
            }

            if (context.CanSelectBranch)
            {
                if (SelectedBranchId is int id)
                {
                    var selected = context.Branches.FirstOrDefault(b => b.Id == id);
                    if (selected is not null)
                    {
                        return $"{selected.Name} ({selected.BranchCode})";
                    }
                }

                return "All branches";
            }

            var ownBranch = context.Branches.FirstOrDefault();
            return ownBranch is not null
                ? $"{ownBranch.Name} ({ownBranch.BranchCode})"
                : "Current branch";
        }
    }

    private int StartItem => result is null || result.TotalCount == 0 ? 0 : ((page - 1) * PageSize) + 1;
    private int EndItem => result is null ? 0 : Math.Min(page * PageSize, result.TotalCount);
    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            context = await Controller.GetAuditLogContextAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }

        await LoadAsync();
    }

    private async Task ApplyPresetAsync(DatePreset preset)
    {
        activePreset = preset;
        var today = DateTime.Today;

        switch (preset)
        {
            case DatePreset.All:
                fromDate = null;
                toDate = null;
                break;
            case DatePreset.Today:
                fromDate = today;
                toDate = today;
                break;
            case DatePreset.Last7Days:
                fromDate = today.AddDays(-6);
                toDate = today;
                break;
            case DatePreset.Last30Days:
                fromDate = today.AddDays(-29);
                toDate = today;
                break;
        }

        await ResetAndLoadAsync();
    }

    private async Task OnManualDateChangedAsync()
    {
        activePreset = !fromDate.HasValue && !toDate.HasValue ? DatePreset.All : DatePreset.None;
        await ResetAndLoadAsync();
    }

    private async Task ClearFiltersAsync()
    {
        search = string.Empty;
        branchFilter = string.Empty;
        tableFilter = string.Empty;
        actionFilter = string.Empty;
        fromDate = null;
        toDate = null;
        activePreset = DatePreset.All;
        await ResetAndLoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        await LoadAsync();
    }

    private async Task ChangePageAsync(int delta)
    {
        var target = page + delta;
        if (target < 1 || target > TotalPages)
        {
            return;
        }

        page = target;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;
        expandedRowIds.Clear();

        try
        {
            result = await Controller.GetAuditLogPageAsync(new AuditLogFilter(
                SelectedBranchId,
                string.IsNullOrWhiteSpace(tableFilter) ? null : tableFilter,
                search,
                fromDate,
                toDate,
                page,
                PageSize,
                string.IsNullOrWhiteSpace(actionFilter) ? null : actionFilter));
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void ToggleDetails(int id)
    {
        if (!expandedRowIds.Add(id))
        {
            expandedRowIds.Remove(id);
        }
    }

    private static bool HasValueChanges(AuditLogRow row) =>
        !string.IsNullOrWhiteSpace(row.OldValues) || !string.IsNullOrWhiteSpace(row.NewValues);

    private static string FormatValues(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return raw;
        }
    }

    private static string ActionBadgeClass(string action)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            return "aud-badge-neutral";
        }

        var normalized = action.ToLowerInvariant();
        if (normalized.Contains("delete") ||
            normalized.Contains("void") ||
            normalized.Contains("reject") ||
            normalized.Contains("cancel") ||
            normalized.Contains("deactivate") ||
            normalized.Contains("refund"))
        {
            return "aud-badge-danger";
        }

        if (normalized.Contains("create") ||
            normalized.Contains("approve") ||
            normalized.Contains("activate") ||
            normalized.Contains("complete") ||
            normalized.Contains("restore") ||
            normalized.Contains("post"))
        {
            return "aud-badge-success";
        }

        if (normalized.Contains("update") ||
            normalized.Contains("edit") ||
            normalized.Contains("adjust") ||
            normalized.Contains("reset") ||
            normalized.Contains("role") ||
            normalized.Contains("permission"))
        {
            return "aud-badge-warn";
        }

        return "aud-badge-neutral";
    }

    private static DateTime ToLocal(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value,
        DateTimeKind.Utc => value.ToLocalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime()
    };

    private static string LocalDate(DateTime value)
    {
        var local = ToLocal(value);
        return local.Date == DateTime.Today
            ? "Today"
            : local.ToString("MMM d, yyyy");
    }

    private static string LocalTime(DateTime value)
    {
        var local = ToLocal(value);
        return local.ToString("h:mm tt");
    }
}
