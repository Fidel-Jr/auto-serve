using AutoServe.Entities.Billing;
using AutoServe.Services.PointOfSale;

namespace AutoServe.Components.Pages.Modules;

public partial class PosTransactions
{
    private const int PageSize = 20;

    private string branchName = string.Empty;
    private string branchCode = string.Empty;
    private bool canSelectBranch;
    private bool canCreateSale;
    private IReadOnlyList<PosBranchOption> branches = Array.Empty<PosBranchOption>();
    private string branchFilter = string.Empty;
    private IReadOnlyList<PosTransactionRow>? items;
    private PosTransactionSummary? summary;
    private int totalCount;
    private int page = 1;
    private string search = string.Empty;
    private string paymentFilter = string.Empty;
    private int? selectedStatus;
    private string errorMessage = string.Empty;
    private bool isInitialLoading = true;
    private bool isLoading;

    private int? SelectedBranchId => int.TryParse(branchFilter, out var id) ? id : null;
    private string BranchLabel
    {
        get
        {
            if (canSelectBranch && SelectedBranchId is int id)
            {
                var selected = branches.FirstOrDefault(b => b.Id == id);
                if (selected is not null)
                {
                    return $"{selected.Name} ({selected.BranchCode})";
                }
            }

            return $"{branchName} ({branchCode})";
        }
    }

    private int TotalPages => Math.Max(1, (int)Math.Ceiling((double)totalCount / PageSize));
    private int StartItem => items is null || items.Count == 0 ? 0 : (page - 1) * PageSize + 1;
    private int EndItem => items is null || items.Count == 0 ? 0 : Math.Min(page * PageSize, totalCount);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            await LoadContextAsync();
            await LoadSummaryAsync();
            await LoadFirstPageAsync();
        }
        finally
        {
            isInitialLoading = false;
        }
    }

    private async Task LoadContextAsync()
    {
        try
        {
            var context = await Controller.GetTransactionContextAsync(SelectedBranchId);
            branchName = context.BranchName;
            branchCode = context.BranchCode;
            canSelectBranch = context.CanSelectBranch;
            canCreateSale = context.CanCreateSale;
            branches = context.Branches;
        }
        catch
        {
            branchName = "—";
            branchCode = "—";
        }
    }

    private async Task LoadSummaryAsync()
    {
        try
        {
            summary = await Controller.GetTransactionSummaryAsync(SelectedBranchId);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
    }

    private async Task OnBranchChangedAsync()
    {
        await LoadSummaryAsync();
        await LoadFirstPageAsync();
    }

    private async Task LoadFirstPageAsync()
    {
        page = 1;
        await LoadPageAsync();
    }

    private async Task LoadPageAsync()
    {
        if (isLoading) return;
        isLoading = true;
        errorMessage = string.Empty;

        try
        {
            int? paymentMethod = int.TryParse(paymentFilter, out var method) ? method : null;

            var result = await Controller.GetTransactionsAsync(new PosTransactionListFilter(
                SelectedBranchId,
                string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
                page,
                PageSize,
                selectedStatus,
                paymentMethod));

            items = result.Items;
            totalCount = result.TotalCount;
            page = result.Page;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task SelectStatusAsync(int? status)
    {
        selectedStatus = status;
        await LoadFirstPageAsync();
    }

    private async Task GoToPreviousPage()
    {
        if (page > 1)
        {
            page--;
            await LoadPageAsync();
        }
    }

    private async Task GoToNextPage()
    {
        if (page * PageSize < totalCount)
        {
            page++;
            await LoadPageAsync();
        }
    }

    private void OpenTransaction(int id) =>
        Navigation.NavigateTo($"/pos/transactions/{id}");

    private static string StatusClass(int status) =>
        status == PosPolicy.PostedStatus ? "pos-badge-posted" : "pos-badge-neutral";

    private static string CountLabel(int count, string singular) =>
        count == 1 ? $"1 {singular}" : $"{count} {singular}s";

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.Date == DateTime.Today
            ? $"Today {local.ToString("h:mm tt")}"
            : local.ToString("MMM d, h:mm tt");
    }

    private static string Peso(decimal value) =>
        $"\u20B1{value:N2}";
}
