using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class LowStock
{
    private const int PageSize = 25;

    private LowStockContext? context;
    private LowStockSummary summary = new(0, 0, 0, 0, 0);
    private IReadOnlyList<LowStockBranchGroup> groups = Array.Empty<LowStockBranchGroup>();
    private bool isLoading = true;
    private bool isRefreshing;
    private string? errorMessage;
    private string search = string.Empty;
    private int categoryId;
    private int branchId;
    private LowStockStatusFilter status = LowStockStatusFilter.All;
    private int page = 1;
    private int totalCount;
    private CancellationTokenSource? searchCts;

    private int TotalPages => Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
    private int ShowingFrom => totalCount == 0 ? 0 : ((page - 1) * PageSize) + 1;
    private int ShowingTo => Math.Min(totalCount, page * PageSize);

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            context = await Controller.GetLowStockContextAsync();
            await LoadPageAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception is UnauthorizedAccessException
                ? exception.Message
                : "The low-stock list could not be loaded. Please try again.";
            context = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task LoadPageAsync()
    {
        var result = await Controller.GetLowStockPageAsync(new LowStockFilter(
            search,
            categoryId > 0 ? categoryId : null,
            status,
            page,
            PageSize,
            branchId > 0 ? branchId : null));

        groups = result.Groups;
        summary = result.Summary;
        totalCount = result.TotalCount;

        if (page > TotalPages && TotalPages > 0)
        {
            page = TotalPages;
            await LoadPageAsync();
        }
    }

    private async Task ReloadAsync()
    {
        isRefreshing = true;
        errorMessage = null;

        try
        {
            await LoadPageAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }
        finally
        {
            isRefreshing = false;
        }
    }

    private async Task SetStatusAsync(LowStockStatusFilter next)
    {
        if (status == next)
        {
            return;
        }

        status = next;
        page = 1;
        await ReloadAsync();
    }

    private async Task OnCategoryChanged(ChangeEventArgs change)
    {
        categoryId = int.TryParse(change.Value?.ToString(), out var value) ? value : 0;
        page = 1;
        await ReloadAsync();
    }

    private async Task OnBranchChanged(ChangeEventArgs change)
    {
        branchId = int.TryParse(change.Value?.ToString(), out var value) ? value : 0;
        page = 1;
        await ReloadAsync();
    }

    private async Task OnSearchInput(ChangeEventArgs change)
    {
        search = change.Value?.ToString() ?? string.Empty;
        page = 1;

        searchCts?.Cancel();
        searchCts?.Dispose();
        searchCts = new CancellationTokenSource();
        var token = searchCts.Token;

        try
        {
            await Task.Delay(300, token);
            await InvokeAsync(ReloadAsync);
        }
        catch (TaskCanceledException)
        {
        }
    }

    private async Task PreviousPageAsync()
    {
        if (page <= 1)
        {
            return;
        }

        page--;
        await ReloadAsync();
    }

    private async Task NextPageAsync()
    {
        if (page >= TotalPages)
        {
            return;
        }

        page++;
        await ReloadAsync();
    }

    private static string RequestHref(LowStockRow row) =>
        $"/purchase-orders/new?partId={row.PartId}&quantity={row.SuggestedQuantity}";
}
