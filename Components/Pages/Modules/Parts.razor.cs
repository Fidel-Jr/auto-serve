using System.Globalization;
using AutoServe.Controllers;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class Parts
{
    private static readonly string[] UnitOptions =
    {
        "pc", "set", "pair", "liter", "quart", "gallon", "kg", "box", "roll", "kit"
    };

    [Parameter] public int? Id { get; set; }

    private IReadOnlyList<PartCategory> categories = Array.Empty<PartCategory>();
    private IReadOnlyList<Supplier> suppliers = Array.Empty<Supplier>();
    private List<BranchStockRow> stockRows = new();
    private int? categoryId;
    private string supplierId = string.Empty;
    private string name = string.Empty;
    private string brand = string.Empty;
    private string unit = string.Empty;
    private string description = string.Empty;
    private string costPriceRaw = string.Empty;
    private string sellingPriceRaw = string.Empty;
    private PartStatus status = PartStatus.Active;

    private int branchId;
    private bool canManageAllBranches;
    private bool canEditStock;
    private string partNumberPreview = "—";
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();
    private string? successMessage;

    private bool IsEdit => Id is > 0;

    private decimal? CostPrice => PartsController.TryParseDecimal(costPriceRaw, out var value) ? value : null;

    private decimal? SellingPrice => PartsController.TryParseDecimal(sellingPriceRaw, out var value) ? value : null;

    private decimal? Margin =>
        CostPrice is { } cost && SellingPrice is { } selling ? selling - cost : null;

    private string MarginText
    {
        get
        {
            if (Margin is not { } margin || SellingPrice is not { } selling || selling <= 0)
            {
                return "—";
            }

            var percent = margin / selling * 100m;
            return $"{Peso(margin)} ({percent.ToString("0.0", CultureInfo.InvariantCulture)}%)";
        }
    }

    private string CategoryName =>
        categories.FirstOrDefault(category => category.Id == categoryId)?.Name ?? "—";

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        _ = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out branchId);
        canManageAllBranches = authState.User.HasClaim(PermissionClaims.Type, Permissions.BranchesViewAll);
        canEditStock = authState.User.HasClaim(PermissionClaims.Type, Permissions.PartsReceiveStock)
            || authState.User.HasClaim(PermissionClaims.Type, Permissions.PartsAdjustStock);

        var canEditPart = authState.User.HasClaim(
            PermissionClaims.Type,
            IsEdit ? Permissions.PartsEdit : Permissions.PartsCreate);

        if (!canEditPart)
        {
            Navigation.NavigateTo("/parts");
            return;
        }

        try
        {
            categories = await Controller.GetCategoriesAsync();
            suppliers = await Controller.GetSuppliersAsync();
            var branches = await Controller.GetBranchesAsync();

            if (!IsEdit)
            {
                stockRows = branches
                    .Where(branch => canManageAllBranches || branch.Id == branchId)
                    .Select(branch => new BranchStockRow
                    {
                        BranchId = branch.Id,
                        BranchCode = branch.BranchCode,
                        BranchName = branch.Name,
                        IsCurrentBranch = branch.Id == branchId,
                        QuantityRaw = "0",
                        ReorderRaw = "5"
                    })
                    .ToList();
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Categories, suppliers and branches could not be loaded. Please try again.";
        }

        if (IsEdit)
        {
            await LoadPartAsync();
            return;
        }

        await RefreshPreviewAsync();
    }

    private async Task LoadPartAsync()
    {
        errorMessage = null;

        try
        {
            var detail = await Controller.GetPartDetailAsync(Id!.Value, branchId);

            if (detail is null)
            {
                errorMessage = "That part could not be found. It may have been removed.";
                return;
            }

            var part = detail.Part;

            partNumberPreview = part.PartNo;
            categoryId = part.CategoryId;
            name = part.Name;
            brand = part.Brand;
            unit = part.Unit;
            description = part.Description;
            costPriceRaw = part.CostPrice.ToString("0.00", CultureInfo.InvariantCulture);
            sellingPriceRaw = part.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture);
            supplierId = part.SupplierId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            status = part.Status == PartStatus.Inactive
                ? PartStatus.Inactive
                : PartStatus.Active;

            stockRows = detail.Stocks
                .Where(stock => canManageAllBranches || stock.BranchId == branchId)
                .Select(stock => new BranchStockRow
                {
                    BranchId = stock.BranchId,
                    BranchCode = stock.BranchCode,
                    BranchName = stock.BranchName,
                    IsCurrentBranch = stock.IsCurrentBranch,
                    QuantityRaw = stock.QuantityOnHand.ToString(CultureInfo.InvariantCulture),
                    ReorderRaw = stock.ReorderLevel.ToString(CultureInfo.InvariantCulture)
                })
                .ToList();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The part could not be loaded. Please try again.";
        }
    }

    private async Task RefreshPreviewAsync()
    {
        if (branchId <= 0)
        {
            partNumberPreview = "—";
            return;
        }

        try
        {
            partNumberPreview = await Controller.PeekNextPartNumberAsync();
        }
        catch
        {
            partNumberPreview = "—";
        }
    }

    private void Cancel()
    {
        successMessage = null;
        Navigation.NavigateTo("/parts");
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        errors = Controller.ValidatePart(
            categoryId,
            name,
            unit,
            costPriceRaw,
            sellingPriceRaw,
            stockRows.Select(s => (s.BranchName, s.HasValidQuantity, s.HasValidReorderLevel)));

        if (errors.Count > 0)
        {
            return;
        }

        if (!IsEdit && branchId <= 0)
        {
            errorMessage = "Cannot determine your branch. Sign in again and retry.";
            return;
        }

        isSaving = true;

        try
        {
            PartsController.TryParseDecimal(costPriceRaw, out var cost);
            PartsController.TryParseDecimal(sellingPriceRaw, out var selling);
            int? selectedSupplierId = int.TryParse(supplierId, out var parsedSupplierId)
                ? parsedSupplierId
                : null;

            var part = new Part
            {
                CategoryId = categoryId!.Value,
                Name = name.Trim(),
                Description = description.Trim(),
                Brand = brand.Trim(),
                Unit = unit.Trim(),
                CostPrice = cost,
                SellingPrice = selling,
                SupplierId = selectedSupplierId,
                Status = status
            };

            var stocks = stockRows
                .Select(row => new PartStockInput(
                    row.BranchId,
                    row.Quantity,
                    row.ReorderLevel))
                .ToList();

            if (IsEdit)
            {
                await Controller.UpdatePartAsync(
                    Id!.Value, part, stocks, branchId, canManageAllBranches);
                Navigation.NavigateTo("/parts");
                return;
            }

            var created = await Controller.CreatePartAsync(
                part, stocks, branchId, canManageAllBranches);

            successMessage = $"Part {created.PartNo} ({created.Name}) saved.";

            ResetForm();
            await RefreshPreviewAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = $"The part could not be saved: {exception.InnerException?.Message ?? exception.Message}";
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Peso(decimal value) =>
        "₱" + value.ToString("N2", CultureInfo.InvariantCulture);

    private void ResetForm()
    {
        categoryId = null;
        supplierId = string.Empty;
        name = string.Empty;
        brand = string.Empty;
        unit = string.Empty;
        description = string.Empty;
        costPriceRaw = string.Empty;
        sellingPriceRaw = string.Empty;
        status = PartStatus.Active;
        errors = Array.Empty<string>();
        errorMessage = null;

        foreach (var stock in stockRows)
        {
            stock.QuantityRaw = "0";
            stock.ReorderRaw = "5";
        }
    }

    private sealed class BranchStockRow
    {
        public int BranchId { get; set; }
        public string BranchCode { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public bool IsCurrentBranch { get; set; }
        public string QuantityRaw { get; set; } = "0";
        public string ReorderRaw { get; set; } = "5";

        public int Quantity => ParseNonNegative(QuantityRaw);

        public int ReorderLevel => ParseNonNegative(ReorderRaw);

        public bool HasValidQuantity => TryParseNonNegative(QuantityRaw);

        public bool HasValidReorderLevel => TryParseNonNegative(ReorderRaw);

        public string Level =>
            Quantity == 0
                ? "outofstock"
                : Quantity <= ReorderLevel
                    ? "lowstock"
                    : "instock";

        public string LevelLabel => Level switch
        {
            "outofstock" => "Out of stock",
            "lowstock" => "Low stock",
            _ => "In stock"
        };

        private static int ParseNonNegative(string? raw) =>
            TryParseNonNegative(raw) ? int.Parse(raw!.Trim(), CultureInfo.InvariantCulture) : 0;

        private static bool TryParseNonNegative(string? raw) =>
            int.TryParse(raw?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            && value is >= 0 and <= 99_999;
    }
}
