using AutoServe.Entities.Part;
using AutoServe.Services.Parts;

namespace AutoServe.Components.Pages.Modules;

public partial class PurchaseOrders
{
    private const int PageSize = 10;

    private static readonly (int? Status, string Label)[] StatusTabs =
    {
        (null, "All"),
        ((int)PurchaseOrderStatus.PendingApproval, "Waiting approval"),
        ((int)PurchaseOrderStatus.Approved, "Approved"),
        ((int)PurchaseOrderStatus.Ordered, "Ordered"),
        ((int)PurchaseOrderStatus.PartiallyReceived, "Partial"),
        ((int)PurchaseOrderStatus.Received, "Received"),
        ((int)PurchaseOrderStatus.Rejected, "Rejected")
    };

    private PurchaseOrderContext? context;
    private PurchaseOrderStats? stats;
    private PurchaseOrderListPage? result;
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private int? statusFilter;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;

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

    private int ColumnCount => context?.CanSelectBranch == true ? 10 : 9;

    private int StartItem => result is null || result.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int EndItem => result is null
        ? 0
        : Math.Min(page * PageSize, result.TotalCount);

    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    private int? SelectedBranchId =>
        int.TryParse(branchFilter, out var value) ? value : null;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            context = await Controller.GetPurchaseOrderContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }

        await LoadAsync();
    }

    private async Task SelectStatusAsync(int? status)
    {
        statusFilter = status;
        page = 1;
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
            if (context is not null)
            {
                stats = await Controller.GetPurchaseOrderStatsAsync(SelectedBranchId);
            }

            result = await Controller.GetPurchaseOrderPageAsync(new PurchaseOrderListFilter(
                SelectedBranchId,
                statusFilter,
                search,
                page,
                PageSize));
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Purchase orders could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy");
    }
}
