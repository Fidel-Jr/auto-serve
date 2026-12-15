using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class RepairOrders
{
    private const int PageSize = 10;

    private static readonly (int? Status, string Label)[] StatusTabs =
    {
        (null, "All"),
        ((int)RepairOrderStatus.PendingInspection, "Pending Inspection"),
        ((int)RepairOrderStatus.AwaitingEstimate, "Awaiting Estimate"),
        ((int)RepairOrderStatus.EstimateSent, "Estimate Sent"),
        ((int)RepairOrderStatus.Approved, "Approved"),
        ((int)RepairOrderStatus.OnHold, "On Hold"),
        ((int)RepairOrderStatus.Declined, "Declined"),
        ((int)RepairOrderStatus.Cancelled, "Cancelled"),
        ((int)RepairOrderStatus.Diagnosing, "Diagnosing"),
        ((int)RepairOrderStatus.AwaitingParts, "Awaiting Parts"),
        ((int)RepairOrderStatus.InProgress, "In Progress"),
        ((int)RepairOrderStatus.Completed, "Completed")
    };

    private RepairOrderListContext? context;
    private RepairOrderPage? result;
    private string search = string.Empty;
    private string technicianFilter = string.Empty;
    private string branchFilter = string.Empty;
    private int? statusFilter;
    private int page = 1;
    private bool isLoading = true;
    private bool canViewCosts;
    private string? errorMessage;
    private int loadVersion;

    private int? SelectedBranchId => int.TryParse(branchFilter, out var branchId) ? branchId : null;

    private int ColumnCount => (canViewCosts ? 8 : 7) + (context?.CanSelectBranch == true ? 1 : 0);

    private int StartItem => result is null || result.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int EndItem => result is null
        ? 0
        : Math.Min(page * PageSize, result.TotalCount);

    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        canViewCosts = CurrentUser.HasPermission(Permissions.RepairOrdersViewCosts)
            || CurrentUser.HasPermission(Permissions.EstimatesViewCosts);

        try
        {
            context = await Controller.GetListContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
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

    private async Task OnBranchChangedAsync()
    {
        technicianFilter = string.Empty;
        try
        {
            context = await Controller.GetListContextAsync(SelectedBranchId);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        await ResetAndLoadAsync();
    }

    private async Task LoadAsync()
    {
        var version = ++loadVersion;

        isLoading = true;
        errorMessage = null;

        try
        {
            var filter = new RepairOrderListFilter(
                search,
                statusFilter,
                int.TryParse(technicianFilter, out var technicianId) ? technicianId : null,
                page,
                PageSize,
                SelectedBranchId);

            var loaded = await Controller.GetPageAsync(filter);

            if (version != loadVersion)
            {
                return;
            }

            result = loaded;
        }
        catch (Exception exception)
        {
            if (version != loadVersion)
            {
                return;
            }

            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Repair orders could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private int CountFor(int? status) => status is null
        ? context?.TotalCount ?? 0
        : context?.StatusCounts.TryGetValue(status.Value, out var count) == true
            ? count
            : 0;

    private static string VehicleLine(RepairOrderListRow row) =>
        string.Join(" ", new[] { row.VehicleMake, row.VehicleModel }
            .Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string? ContextActionLabel(int status) => (RepairOrderStatus)status switch
    {
        RepairOrderStatus.PendingInspection or RepairOrderStatus.Diagnosing => "Encode job card",
        RepairOrderStatus.AwaitingEstimate => "Price estimate",
        RepairOrderStatus.EstimateSent => "Record response",
        _ => null
    };

    private static string ContextActionHref(RepairOrderListRow row) => (RepairOrderStatus)row.Status switch
    {
        RepairOrderStatus.AwaitingEstimate or RepairOrderStatus.EstimateSent => $"/estimates/{row.Id}",
        _ => $"/repair-orders/{row.Id}/job-card"
    };

    private static string ContextActionPermission(int status) => (RepairOrderStatus)status switch
    {
        RepairOrderStatus.PendingInspection or RepairOrderStatus.Diagnosing => Permissions.RepairOrdersRecordWork,
        RepairOrderStatus.AwaitingEstimate => Permissions.EstimatesPrice,
        _ => Permissions.EstimatesApprove
    };

    private static string RelativeTime(DateTime updatedAt)
    {
        var utc = updatedAt.Kind == DateTimeKind.Local
            ? updatedAt.ToUniversalTime()
            : DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc);
        var delta = DateTime.UtcNow - utc;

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
