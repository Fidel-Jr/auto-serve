using AutoServe.Services.Oversight;

namespace AutoServe.Components.Pages.Modules;

public partial class Oversight
{
    private const int PageSize = 15;

    private IReadOnlyList<OversightBranchOption> branches = Array.Empty<OversightBranchOption>();
    private OversightPage? result;
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private string typeFilter = string.Empty;
    private string statusFilter = string.Empty;
    private DateTime? fromDate;
    private DateTime? toDate;
    private bool selfApprovedOnly;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;

    private int? SelectedBranchId => int.TryParse(branchFilter, out var value) ? value : null;
    private int? SelectedType => int.TryParse(typeFilter, out var value) ? value : null;
    private int? SelectedStatus => int.TryParse(statusFilter, out var value) ? value : null;

    private int StartItem => result is null || result.TotalCount == 0 ? 0 : ((page - 1) * PageSize) + 1;
    private int EndItem => result is null ? 0 : Math.Min(page * PageSize, result.TotalCount);
    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            branches = await Controller.GetOversightBranchesAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }

        await LoadAsync();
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

        try
        {
            result = await Controller.GetOversightPageAsync(new OversightFilter(
                SelectedBranchId,
                SelectedType,
                selfApprovedOnly,
                page,
                PageSize,
                SelectedStatus,
                fromDate,
                toDate,
                search));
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

    private static string WaitingNote(OversightSummary summary)
    {
        if (summary.WaitingCount == 0)
        {
            return "None waiting";
        }

        return summary.OldestWaitingDays switch
        {
            null or 0 => "Oldest raised today",
            1 => "Oldest 1 day",
            var d => $"Oldest {d} days"
        };
    }

    private static string WaitingAge(DateTime createdAt)
    {
        var days = (int)Math.Max(0, (DateTime.UtcNow - createdAt).TotalDays);
        return days == 0 ? "Waiting today" : days == 1 ? "Waiting 1 day" : $"Waiting {days} days";
    }

    private static string CountLabel(int count, string singular) =>
        count == 1 ? $"1 {singular}" : $"{count} {singular}s";

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy h:mm tt");
    }
}
