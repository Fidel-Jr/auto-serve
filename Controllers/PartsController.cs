using System.Globalization;
using AutoServe.Entities.Part;
using AutoServe.Services.Parts;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Parts & Inventory module, coordinating between the Blazor views and parts/inventory services.
/// </summary>
public sealed class PartsController
{
    private readonly IPartsCatalogService _partsCatalog;
    private readonly ILowStockService _lowStock;
    private readonly IPartsIssueService _partsIssue;
    private readonly IPurchaseOrderService _purchaseOrder;
    private readonly IStockMovementsService _stockMovements;
    private readonly IStockService _stockPosting;

    public PartsController(
        IPartsCatalogService partsCatalog,
        ILowStockService lowStock,
        IPartsIssueService partsIssue,
        IPurchaseOrderService purchaseOrder,
        IStockMovementsService stockMovements,
        IStockService stockPosting)
    {
        _partsCatalog = partsCatalog;
        _lowStock = lowStock;
        _partsIssue = partsIssue;
        _purchaseOrder = purchaseOrder;
        _stockMovements = stockMovements;
        _stockPosting = stockPosting;
    }

    // --- Part Categories ---
    public Task<PartCategory?> GetCategoryAsync(int id) => _partsCatalog.GetCategoryAsync(id);
    public Task<IReadOnlyList<PartCategoryRow>> GetCategoryRecordsAsync() => _partsCatalog.GetCategoryRecordsAsync();
    public Task<PartCategory> CreateCategoryAsync(string name, string description) => _partsCatalog.CreateCategoryAsync(name, description);
    public Task<PartCategory> UpdateCategoryAsync(int id, string name, string description) => _partsCatalog.UpdateCategoryAsync(id, name, description);

    public string? ValidateCategory(string name, string description)
    {
        var trimmedName = name.Trim();
        var trimmedDescription = description.Trim();

        if (trimmedName.Length == 0)
        {
            return "Enter a category name.";
        }

        if (trimmedName.Length > 100)
        {
            return "Category names cannot be longer than 100 characters.";
        }

        if (trimmedDescription.Length > 255)
        {
            return "Category descriptions cannot be longer than 255 characters.";
        }

        return null;
    }

    // --- Parts Catalog ---
    public Task<IReadOnlyList<PartCategory>> GetCategoriesAsync() => _partsCatalog.GetCategoriesAsync();
    public Task<IReadOnlyList<Supplier>> GetSuppliersAsync() => _partsCatalog.GetSuppliersAsync();
    public Task<IReadOnlyList<AutoServe.Entities.Branch.Branch>> GetBranchesAsync() => _partsCatalog.GetBranchesAsync();
    public Task<PartDetail?> GetPartDetailAsync(int id, int branchId) => _partsCatalog.GetDetailAsync(id, branchId);
    public Task<string> PeekNextPartNumberAsync() => _partsCatalog.PeekNextPartNumberAsync();
    public Task<PartCatalogStats> GetPartStatsAsync(int branchId) => _partsCatalog.GetStatsAsync(branchId);
    public Task<PartPage> GetPartsPageAsync(PartListFilter filter) => _partsCatalog.GetPageAsync(filter);

    public Task<Part> CreatePartAsync(Part part, IReadOnlyList<PartStockInput> stocks, int branchId, bool canManageAllBranches) =>
        _partsCatalog.CreateAsync(part, stocks, branchId, canManageAllBranches);

    public Task UpdatePartAsync(int id, Part part, IReadOnlyList<PartStockInput> stocks, int branchId, bool canManageAllBranches) =>
        _partsCatalog.UpdateAsync(id, part, stocks, branchId, canManageAllBranches);

    public List<string> ValidatePart(
        int? categoryId,
        string name,
        string unit,
        string costPriceRaw,
        string sellingPriceRaw,
        IEnumerable<(string BranchName, bool HasValidQuantity, bool HasValidReorderLevel)> stockRows)
    {
        var results = new List<string>();

        if (categoryId is null or <= 0)
        {
            results.Add("Select a category.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            results.Add("Part name is required.");
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            results.Add("Select a unit.");
        }

        if (!TryParseDecimal(costPriceRaw, out var cost) || cost < 0 || cost > 99_999_999.99m)
        {
            results.Add("Cost price must be a valid amount.");
        }

        if (!TryParseDecimal(sellingPriceRaw, out var selling) || selling <= 0 || selling > 99_999_999.99m)
        {
            results.Add("Selling price must be greater than 0.");
        }

        if (selling > 0 && cost > selling)
        {
            results.Add("Selling price should not be lower than the cost price.");
        }

        foreach (var stock in stockRows)
        {
            if (!stock.HasValidQuantity)
            {
                results.Add($"On hand for {stock.BranchName} must be a whole number between 0 and 99,999.");
            }

            if (!stock.HasValidReorderLevel)
            {
                results.Add($"Reorder level for {stock.BranchName} must be a whole number between 0 and 99,999.");
            }
        }

        return results;
    }

    public static bool TryParseDecimal(string? raw, out decimal value)
    {
        var text = raw?.Trim();

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value);
    }

    // --- Low Stock & Inventory Dashboard ---
    public Task<LowStockContext> GetLowStockContextAsync() => _lowStock.GetContextAsync();
    public Task<LowStockDashboard> GetLowStockDashboardAsync() => _lowStock.GetDashboardAsync();
    public Task<LowStockPage> GetLowStockPageAsync(LowStockFilter filter) => _lowStock.GetPageAsync(filter);
    public Task<PurchaseOrderStats> GetPurchaseOrderStatsAsync(int? branchId) => _purchaseOrder.GetStatsAsync(branchId);
    public Task<PurchaseOrderListPage> GetPurchaseOrderPageAsync(PurchaseOrderListFilter filter) => _purchaseOrder.GetPageAsync(filter);

    // --- Parts Issue ---
    public Task<PartsIssueQueueContext> GetIssueQueueAsync(PartsIssueQueueFilter filter) => _partsIssue.GetQueueAsync(filter);
    public Task<PartsIssuedHistoryPage> GetIssuedHistoryAsync(PartsIssuedHistoryFilter filter) => _partsIssue.GetIssuedHistoryAsync(filter);
    public Task IssuePartAsync(IssuePartRequest request) => _partsIssue.IssueAsync(request);

    public Task LinkPartAsync(int repairOrderPartId, int partId) => _partsIssue.LinkPartAsync(repairOrderPartId, partId);

    // --- Stock Movements & Adjustments ---
    public Task<StockMovementContext> GetStockMovementContextAsync() => _stockMovements.GetContextAsync();
    public Task<StockMovementFormContext> GetStockMovementFormContextAsync() => _stockMovements.GetFormContextAsync();
    public Task<StockMovementPage> GetStockMovementsAsync(StockMovementFilter filter) => _stockMovements.GetMovementsAsync(filter);
    public Task<PendingStockAdjustmentPage> GetPendingAdjustmentsAsync(PendingStockAdjustmentFilter filter) => _stockMovements.GetPendingAdjustmentsAsync(filter);
    public Task<StockPostingResult> PostStockMovementAsync(PostStockMovementRequest request) => _stockMovements.PostAsync(request);
    public Task ApproveStockAdjustmentAsync(int id, string? remarks) => _stockPosting.ApproveAsync(id, remarks);
    public Task RejectStockAdjustmentAsync(int id, string? remarks) => _stockPosting.RejectAsync(id, remarks);
}
