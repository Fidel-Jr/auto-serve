using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class StockMovements
{
    private const int PageSize = 12;

    private enum MovementTab
    {
        History,
        Pending
    }

    private MovementTab activeTab = MovementTab.History;
    private StockMovementContext? context;
    private StockMovementPage? movements;
    private PendingStockAdjustmentPage? pending;

    [SupplyParameterFromQuery(Name = "tab")]
    public string? Tab { get; set; }

    [SupplyParameterFromQuery(Name = "notice")]
    public string? Notice { get; set; }

    private string search = string.Empty;
    private string typeFilter = string.Empty;
    private string branchFilter = string.Empty;
    private DateTime? fromDate;
    private DateTime? toDate;

    private int page = 1;
    private int pendingPage = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private string? successMessage;

    private PendingStockAdjustmentRow? selectedApproval;
    private bool isRejecting;
    private string decisionRemarks = string.Empty;
    private bool isDeciding;
    private string? decisionError;

    private string BranchLabel
    {
        get
        {
            if (context is null)
            {
                return "this branch";
            }

            if (context.CanSelectBranch && int.TryParse(branchFilter, out var branchId))
            {
                var branch = context.Branches.FirstOrDefault(candidate => candidate.Id == branchId);
                if (branch is not null)
                {
                    return $"{branch.Name} ({branch.BranchCode})";
                }
            }

            return $"{context.BranchName} ({context.BranchCode})";
        }
    }

    private int HistoryColumns => context?.CanSelectBranch == true ? 11 : 10;

    private int PendingColumns => (context?.CanSelectBranch == true ? 8 : 7) +
        (context?.CanApprove == true ? 1 : 0);

    private int HistoryStartItem => movements is null || movements.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int HistoryEndItem => movements is null
        ? 0
        : Math.Min(page * PageSize, movements.TotalCount);

    private int HistoryTotalPages => movements is null || movements.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(movements.TotalCount / (double)PageSize);

    private int PendingStartItem => pending is null || pending.TotalCount == 0
        ? 0
        : ((pendingPage - 1) * PageSize) + 1;

    private int PendingEndItem => pending is null
        ? 0
        : Math.Min(pendingPage * PageSize, pending.TotalCount);

    private int PendingTotalPages => pending is null || pending.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(pending.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        if (string.Equals(Tab, "pending", StringComparison.OrdinalIgnoreCase))
        {
            activeTab = MovementTab.Pending;
        }

        if (!string.IsNullOrWhiteSpace(Notice))
        {
            successMessage = Notice;
        }

        try
        {
            context = await Controller.GetStockMovementContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Stock movements could not be loaded. Please try again.";
        }

        await LoadAsync();
    }

    private async Task SelectTabAsync(MovementTab tab)
    {
        if (activeTab == tab)
        {
            return;
        }

        activeTab = tab;
        successMessage = null;
        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        pendingPage = 1;
        successMessage = null;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            if (activeTab == MovementTab.History)
            {
                var branchId = int.TryParse(branchFilter, out var parsedBranch) ? parsedBranch : (int?)null;
                var movementType = int.TryParse(typeFilter, out var parsedType) ? parsedType : (int?)null;

                movements = await Controller.GetStockMovementsAsync(new StockMovementFilter(
                    branchId,
                    movementType,
                    search,
                    fromDate,
                    toDate,
                    page,
                    PageSize));
            }
            else
            {
                var branchId = int.TryParse(branchFilter, out var parsedBranch) ? parsedBranch : (int?)null;

                pending = await Controller.GetPendingAdjustmentsAsync(new PendingStockAdjustmentFilter(
                    branchId,
                    search,
                    pendingPage,
                    PageSize));
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Stock movements could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task ChangeHistoryPageAsync(int delta)
    {
        var target = page + delta;

        if (target < 1 || target > HistoryTotalPages)
        {
            return;
        }

        page = target;
        await LoadAsync();
    }

    private async Task ChangePendingPageAsync(int delta)
    {
        var target = pendingPage + delta;

        if (target < 1 || target > PendingTotalPages)
        {
            return;
        }

        pendingPage = target;
        await LoadAsync();
    }

    private void OpenForm()
    {
        Navigation.NavigateTo("/stock-movements/new");
    }

    private void OpenDecision(PendingStockAdjustmentRow row, bool reject)
    {
        selectedApproval = row;
        isRejecting = reject;
        decisionRemarks = string.Empty;
        decisionError = null;
    }

    private void CloseDecision()
    {
        if (isDeciding)
        {
            return;
        }

        selectedApproval = null;
    }

    private async Task SubmitDecisionAsync()
    {
        if (selectedApproval is null || isDeciding)
        {
            return;
        }

        isDeciding = true;
        decisionError = null;

        try
        {
            if (isRejecting)
            {
                await Controller.RejectStockAdjustmentAsync(selectedApproval.Id, decisionRemarks);
                successMessage = $"Rejected the stock adjustment for {selectedApproval.PartNo}.";
            }
            else
            {
                await Controller.ApproveStockAdjustmentAsync(selectedApproval.Id, decisionRemarks);
                successMessage = $"Approved and posted the stock adjustment for {selectedApproval.PartNo}.";
            }

            selectedApproval = null;
            activeTab = MovementTab.Pending;
            await LoadAsync();
        }
        catch (Exception exception)
        {
            decisionError = exception.Message;
        }
        finally
        {
            isDeciding = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy h:mm tt");
    }

    private static string TimeAgo(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        var delta = DateTime.Now - local;

        if (delta < TimeSpan.Zero)
        {
            delta = TimeSpan.Zero;
        }

        if (delta.TotalMinutes < 1)
        {
            return "Just now";
        }

        if (delta.TotalMinutes < 60)
        {
            var minutes = (int)delta.TotalMinutes;
            return minutes == 1 ? "1 min ago" : $"{minutes} min ago";
        }

        if (delta.TotalHours < 24)
        {
            var hours = (int)delta.TotalHours;
            return hours == 1 ? "1 hr ago" : $"{hours} hrs ago";
        }

        if (delta.TotalDays < 2)
        {
            return "Yesterday";
        }

        return $"{(int)delta.TotalDays} days ago";
    }
}
