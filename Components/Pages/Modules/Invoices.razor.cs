using AutoServe.Entities.Billing;
using AutoServe.Services.Billing;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class Invoices
{
    private const int PageSize = 10;

    private static readonly (int? Status, string Label)[] StatusTabs =
    {
        (null, "All"),
        //(-1, "Unpaid (aging)"),
        ((int)InvoicePaymentStatus.Unpaid, "Unpaid"),
        ((int)InvoicePaymentStatus.PartiallyPaid, "Partially paid"),
        ((int)InvoicePaymentStatus.Paid, "Paid"),
        ((int)InvoicePaymentStatus.Voided, "Voided")
    };

    private InvoiceListContext? context;
    private InvoiceStats? stats;
    private InvoiceListPage? result;
    private IReadOnlyList<ReadyToInvoiceRow> readyOrders = Array.Empty<ReadyToInvoiceRow>();
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private int? statusFilter;
    private int? creatingOrderId;
    private int? pendingOverrideOrderId;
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
            context = await Controller.GetInvoiceListContextAsync();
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

    private Task CreateInvoiceAsync(int repairOrderId) =>
        CreateInvoiceAsync(repairOrderId, overrideCreditLimit: false);

    private async Task CreateInvoiceAsync(int repairOrderId, bool overrideCreditLimit)
    {
        if (context?.CanCreate != true || creatingOrderId is not null)
        {
            return;
        }

        creatingOrderId = repairOrderId;
        errorMessage = null;
        pendingOverrideOrderId = null;

        try
        {
            var invoiceId = await Controller.CreateInvoiceFromRepairOrderAsync(repairOrderId, overrideCreditLimit);
            await LoadAsync();
            Navigation.NavigateTo($"/invoices/{invoiceId}");
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
            if (!overrideCreditLimit &&
                exception.Message.Contains("credit limit", StringComparison.OrdinalIgnoreCase))
            {
                pendingOverrideOrderId = repairOrderId;
            }
        }
        finally
        {
            creatingOrderId = null;
        }
    }

    private async Task LoadAsync()
    {
        isLoading = true;

        try
        {
            if (context is not null)
            {
                stats = await Controller.GetInvoiceStatsAsync(SelectedBranchId);
                readyOrders = await Controller.GetReadyToInvoiceAsync(SelectedBranchId);
            }

            result = await Controller.GetInvoicesPageAsync(new InvoiceListFilter(
                SelectedBranchId,
                statusFilter,
                search,
                page,
                PageSize));
        }
catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            var msg = exception.Message;
            if (exception.InnerException != null)
            {
                msg += " | Inner: " + exception.InnerException.Message;
            }
            errorMessage = msg;
        }
        finally
        {
            isLoading = false;
        }
    }

    private int StatusCount(int? status) =>
        stats is not null && stats.StatusCounts.TryGetValue(status ?? 0, out var count)
            ? count
            : 0;

    private static int OverdueDays(DateOnly dueDate) =>
        Math.Max(0, DateOnly.FromDateTime(DateTime.UtcNow).DayNumber - dueDate.DayNumber);

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy");
    }
}
