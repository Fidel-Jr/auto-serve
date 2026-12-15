using AutoServe.Entities;
using AutoServe.Services.Approvals;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class Approvals
{
    private const int PageSize = 10;

    private static readonly (int Status, string Label)[] StatusTabs =
    {
        (ApprovalRequestStatus.Pending, "Waiting"),
        (ApprovalRequestStatus.Approved, "Approved"),
        (ApprovalRequestStatus.Rejected, "Rejected")
    };

    private static readonly (int? RequestType, string Label)[] TypeTabs =
    {
        (null, "All"),
        (ApprovalRequestTypes.PurchaseOrder, "Purchase orders"),
        (ApprovalRequestTypes.StockAdjustment, "Stock adjustments"),
        (ApprovalRequestTypes.EstimateDiscount, "Estimate discounts"),
        (ApprovalRequestTypes.POSDiscount, "POS discounts"),
        (ApprovalRequestTypes.VoidInvoice, "Invoice voids"),
        (ApprovalRequestTypes.Refund, "Invoice refunds")
    };

    private ApprovalInboxContext? context;
    private ApprovalInboxStats? stats;
    private ApprovalInboxPage? result;
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private int? typeFilter;
    private int statusFilter = ApprovalRequestStatus.Pending;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private string? successMessage;

    private ApprovalInboxRow? selected;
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

    private int ColumnCount => context?.CanSelectBranch == true ? 8 : 7;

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
            context = await Controller.GetApprovalsContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }

        await LoadAsync();
    }

    private async Task SelectStatusAsync(int status)
    {
        if (statusFilter == status)
        {
            return;
        }

        statusFilter = status;
        page = 1;
        successMessage = null;
        await LoadAsync();
    }

    private async Task SelectTypeAsync(int? requestType)
    {
        if (typeFilter == requestType)
        {
            return;
        }

        typeFilter = requestType;
        page = 1;
        successMessage = null;
        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        successMessage = null;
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
            stats = await Controller.GetApprovalsStatsAsync(SelectedBranchId);

            result = await Controller.GetPendingApprovalsAsync(new ApprovalInboxFilter(
                SelectedBranchId,
                typeFilter,
                search,
                page,
                PageSize,
                statusFilter));
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void OpenDecision(ApprovalInboxRow row, bool reject)
    {
        selected = row;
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

        selected = null;
    }

    private async Task SubmitDecisionAsync()
    {
        if (selected is null || isDeciding)
        {
            return;
        }

        if (isRejecting && string.IsNullOrWhiteSpace(decisionRemarks))
        {
            decisionError = "Enter a reason for rejecting the request.";
            return;
        }

        isDeciding = true;
        decisionError = null;
        successMessage = null;

        try
        {
            if (isRejecting)
            {
                await Controller.RejectAsync(selected.Id, decisionRemarks);
                successMessage = $"Rejected the {selected.RequestTypeText.ToLowerInvariant()} " +
                    $"request for {selected.ReferenceLabel}.";
            }
            else
            {
                await Controller.ApproveAsync(selected.Id, decisionRemarks);
                successMessage = selected switch
                {
                    _ when selected.IsPurchaseOrder => $"Approved purchase request {selected.ReferenceLabel}.",
                    _ when selected.IsStockAdjustment => $"Approved and posted the stock adjustment for {selected.ReferenceLabel}.",
                    _ when selected.IsPosDiscount => $"Approved the POS discount for {selected.ReferenceLabel}.",
                    _ when selected.IsVoid => $"Voided the invoice {selected.ReferenceLabel}.",
                    _ when selected.IsRefund => $"Approved the refund for {selected.ReferenceLabel}.",
                    _ => $"Approved the request for {selected.ReferenceLabel}."
                };
            }

            selected = null;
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

    private static string StatusText(int status) => status switch
    {
        ApprovalRequestStatus.Pending => "Waiting",
        ApprovalRequestStatus.Approved => "Approved",
        ApprovalRequestStatus.Rejected => "Rejected",
        _ => "Unknown"
    };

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
