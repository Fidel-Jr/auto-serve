using System.Globalization;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class PartsList
{
    private const int PageSize = 8;

    [SupplyParameterFromQuery(Name = "search")]
    public string? SearchQuery { get; set; }

    private PartCatalogStats stats = new(0, 0, 0, 0, 0m);
    private PartPage? result;
    private IReadOnlyList<PartCategory> categories = Array.Empty<PartCategory>();
    private string search = string.Empty;
    private string categoryFilter = string.Empty;
    private string stockFilter = string.Empty;
    private string statusFilter = string.Empty;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

    private string BranchName { get; set; } = "this branch";
    private bool canManageCategories;
    private bool canCreatePart;
    private bool canEditPart;
    private int branchId;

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
        search = SearchQuery?.Trim() ?? string.Empty;

        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        var branch = authState.User.FindFirst("branch")?.Value;

        _ = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out branchId);
        canManageCategories = authState.User.HasClaim(PermissionClaims.Type, Permissions.PartCategoriesEdit);
        canCreatePart = authState.User.HasClaim(PermissionClaims.Type, Permissions.PartsCreate);
        canEditPart = authState.User.HasClaim(PermissionClaims.Type, Permissions.PartsEdit);

        if (!string.IsNullOrWhiteSpace(branch))
        {
            BranchName = branch;
        }

        try
        {
            stats = await Controller.GetPartStatsAsync(branchId);
            categories = await Controller.GetCategoriesAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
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
        var version = ++loadVersion;

        isLoading = true;
        errorMessage = null;

        try
        {
            var filter = new PartListFilter(
                branchId,
                search,
                int.TryParse(categoryFilter, out var categoryId) && categoryId > 0 ? categoryId : null,
                ParseStockFilter(stockFilter),
                ParseStatus(statusFilter),
                page,
                PageSize);

            var loaded = await Controller.GetPartsPageAsync(filter);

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
            errorMessage = "Parts could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private static PartStatus? ParseStatus(string? value) =>
        Enum.TryParse<PartStatus>(value, ignoreCase: true, out var parsed) ? parsed : null;

    private static PartStockFilter? ParseStockFilter(string? value) =>
        Enum.TryParse<PartStockFilter>(value, ignoreCase: true, out var parsed) ? parsed : null;

    private static string StockLevelOf(PartListRow row) =>
        row.QuantityOnHand == 0
            ? "outofstock"
            : row.QuantityOnHand <= row.ReorderLevel
                ? "lowstock"
                : "instock";

    private static string StockLabel(string level) => level switch
    {
        "outofstock" => "Out of stock",
        "lowstock" => "Low stock",
        _ => "In stock"
    };

    private static string Peso(decimal value) =>
        "₱" + value.ToString("N2", CultureInfo.InvariantCulture);
}
