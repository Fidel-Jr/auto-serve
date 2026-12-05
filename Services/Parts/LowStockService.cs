using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

public enum LowStockStatusFilter
{
    All = 0,
    OutOfStock = 1,
    LowStock = 2
}

public sealed record LowStockCategoryOption(int Id, string Name);

public sealed record LowStockBranchOption(int Id, string Name, string BranchCode);

public sealed record LowStockContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanRequestPurchase,
    IReadOnlyList<LowStockCategoryOption> Categories,
    IReadOnlyList<LowStockBranchOption>? Branches = null);

public sealed record LowStockFilter(
    string? Search,
    int? CategoryId,
    LowStockStatusFilter Status,
    int Page,
    int PageSize,
    int? BranchId = null);

public sealed record LowStockOnOrderLine(
    string PoNumber,
    int Quantity,
    int Status,
    string StatusText);

public sealed record LowStockRow(
    int PartId,
    int BranchId,
    string BranchName,
    string BranchCode,
    string PartNo,
    string PartName,
    string CategoryName,
    string Unit,
    int QuantityOnHand,
    int ReorderLevel,
    int Shortfall,
    int SuggestedQuantity,
    int OnOrderQuantity,
    IReadOnlyList<LowStockOnOrderLine> OnOrderLines,
    int WaitingOnRepairOrders,
    bool CanRequestPurchase)
{
    public bool IsOutOfStock => QuantityOnHand <= 0;

    public bool IsCoveredByOrder => Shortfall > 0 && OnOrderQuantity >= Shortfall;

    public string StatusText => IsOutOfStock ? "Out of stock" : "Low stock";
}

public sealed record LowStockSummary(
    int PartsToReorder,
    int OutOfStock,
    int LowStock,
    int OnOrder,
    int NeededByRepairs);

public sealed record LowStockBranchGroup(
    int BranchId,
    string BranchName,
    string BranchCode,
    IReadOnlyList<LowStockRow> Items);

public sealed record LowStockPage(
    IReadOnlyList<LowStockBranchGroup> Groups,
    int TotalCount,
    int Page,
    int PageSize,
    LowStockSummary Summary);

public sealed record LowStockDashboard(
    LowStockSummary Summary,
    IReadOnlyList<LowStockRow> TopRows);

public interface ILowStockService
{
    Task<LowStockContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<LowStockPage> GetPageAsync(
        LowStockFilter filter,
        CancellationToken cancellationToken = default);

    Task<LowStockDashboard> GetDashboardAsync(
        int topCount = 5,
        CancellationToken cancellationToken = default);
}

public sealed class LowStockService : ILowStockService
{
    private static readonly int[] OpenPurchaseOrderStatuses =
    {
        (int)PurchaseOrderStatus.PendingApproval,
        (int)PurchaseOrderStatus.Approved,
        (int)PurchaseOrderStatus.Ordered,
        (int)PurchaseOrderStatus.PartiallyReceived
    };

    private static readonly int[] WaitingRepairOrderStatuses =
    {
        (int)RepairOrderStatus.Approved,
        (int)RepairOrderStatus.InProgress,
        (int)RepairOrderStatus.AwaitingParts
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public LowStockService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<LowStockContext> GetContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var branchId = _currentUser.BranchId;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        BranchEntity? branch = null;

        if (branchId is int currentBranchId)
        {
            branch = await dbContext.Branches
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    candidate => candidate.Id == currentBranchId && !candidate.IsDeleted,
                    cancellationToken);
        }

        if (!canSelectBranch && branch is null)
        {
            throw new InvalidOperationException("Your branch could not be found.");
        }

        var categories = await dbContext.PartCategories
            .AsNoTracking()
            .Where(category => !category.IsDeleted)
            .OrderBy(category => category.Name)
            .Select(category => new LowStockCategoryOption(category.Id, category.Name))
            .ToListAsync(cancellationToken);

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(candidate => !candidate.IsDeleted)
                .OrderBy(candidate => candidate.Name)
                .Select(candidate => new LowStockBranchOption(candidate.Id, candidate.Name, candidate.BranchCode))
                .ToListAsync(cancellationToken)
            : new List<LowStockBranchOption>();

        return new LowStockContext(
            canSelectBranch ? "All branches" : branch!.Name,
            canSelectBranch ? "ALL" : branch!.BranchCode,
            canSelectBranch,
            CanRequestPurchase(canSelectBranch),
            categories,
            branches);
    }

    public async Task<LowStockPage> GetPageAsync(
        LowStockFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var branchId = canSelectBranch
            ? (filter.BranchId is > 0 ? filter.BranchId : null)
            : RequireBranchId();
        var canRequest = CanRequestPurchase(canSelectBranch);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await LoadRowsAsync(
            dbContext,
            branchId,
            filter.Search,
            filter.CategoryId,
            canRequest,
            cancellationToken);

        var summary = BuildSummary(rows);

        var filtered = filter.Status switch
        {
            LowStockStatusFilter.OutOfStock => rows.Where(row => row.IsOutOfStock),
            LowStockStatusFilter.LowStock => rows.Where(row => !row.IsOutOfStock),
            _ => rows
        };

        var sorted = canSelectBranch
            ? filtered
                .OrderBy(row => row.BranchName)
                .ThenBy(row => row.BranchCode)
                .ThenByDescending(row => row.IsOutOfStock)
                .ThenByDescending(row => row.Shortfall)
                .ThenBy(row => row.PartNo)
            : filtered
                .OrderByDescending(row => row.IsOutOfStock)
                .ThenByDescending(row => row.Shortfall)
                .ThenBy(row => row.PartNo);

        var pageRows = sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var groups = pageRows
            .GroupBy(row => row.BranchId)
            .Select(group => new LowStockBranchGroup(
                group.Key,
                group.First().BranchName,
                group.First().BranchCode,
                group.ToList()))
            .ToList();

        return new LowStockPage(
            groups,
            filtered.Count(),
            page,
            pageSize,
            summary);
    }

    public async Task<LowStockDashboard> GetDashboardAsync(
        int topCount = 5,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var take = Math.Clamp(topCount, 1, 20);
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var branchId = canSelectBranch ? (int?)null : RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await LoadRowsAsync(
            dbContext,
            branchId,
            search: null,
            categoryId: null,
            canRequest: CanRequestPurchase(canSelectBranch),
            cancellationToken);

        var topRows = rows
            .OrderByDescending(row => row.IsOutOfStock)
            .ThenByDescending(row => row.Shortfall)
            .ThenBy(row => row.BranchName)
            .ThenBy(row => row.PartNo)
            .Take(take)
            .ToList();

        return new LowStockDashboard(BuildSummary(rows), topRows);
    }

    private static LowStockSummary BuildSummary(IReadOnlyList<LowStockRow> rows) =>
        new(
            rows.Count,
            rows.Count(row => row.IsOutOfStock),
            rows.Count(row => !row.IsOutOfStock),
            rows.Count(row => row.OnOrderQuantity > 0),
            rows.Sum(row => row.WaitingOnRepairOrders));

    private async Task<List<LowStockRow>> LoadRowsAsync(
        AppDbContext dbContext,
        int? branchId,
        string? search,
        int? categoryId,
        bool canRequest,
        CancellationToken cancellationToken)
    {
        var query = dbContext.PartStocks
            .AsNoTracking()
            .Include(stock => stock.Part)
                .ThenInclude(part => part!.Category)
            .Include(stock => stock.Branch)
            .Where(stock =>
                !stock.IsDeleted &&
                stock.ReorderLevel > 0 &&
                stock.QuantityOnHand <= stock.ReorderLevel &&
                stock.Part != null &&
                !stock.Part.IsDeleted &&
                stock.Part.Status == PartStatus.Active &&
                stock.Branch != null &&
                !stock.Branch.IsDeleted);

        if (branchId is int scopedBranchId)
        {
            query = query.Where(stock => stock.BranchId == scopedBranchId);
        }

        if (categoryId is int scopedCategoryId)
        {
            query = query.Where(stock => stock.Part!.CategoryId == scopedCategoryId);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(stock =>
                EF.Functions.Like(stock.Part!.Name, pattern) ||
                EF.Functions.Like(stock.Part!.PartNo, pattern));
        }

        var stocks = await query.ToListAsync(cancellationToken);

        if (stocks.Count == 0)
        {
            return new List<LowStockRow>();
        }

        var partIds = stocks.Select(stock => stock.PartId).Distinct().ToList();
        var branchIds = stocks.Select(stock => stock.BranchId).Distinct().ToList();

        var onOrderByKey = await LoadOnOrderLinesAsync(
            dbContext,
            partIds,
            branchIds,
            cancellationToken);
        var waitingByKey = await LoadWaitingQuantitiesAsync(
            dbContext,
            partIds,
            branchIds,
            cancellationToken);

        return stocks
            .Select(stock =>
            {
                var key = (stock.BranchId, stock.PartId);
                var lines = onOrderByKey.TryGetValue(key, out var found)
                    ? found
                    : new List<LowStockOnOrderLine>();
                var onOrderQuantity = lines.Sum(line => line.Quantity);
                var waitingQuantity = waitingByKey.TryGetValue(key, out var waiting)
                    ? waiting
                    : 0;
                var shortfall = Math.Max(0, stock.ReorderLevel - stock.QuantityOnHand);
                var suggested = Math.Max(1, (2 * stock.ReorderLevel) - stock.QuantityOnHand);
                var covered = shortfall > 0 && onOrderQuantity >= shortfall;

                return new LowStockRow(
                    stock.PartId,
                    stock.BranchId,
                    stock.Branch?.Name ?? "Unknown branch",
                    stock.Branch?.BranchCode ?? string.Empty,
                    stock.Part?.PartNo ?? string.Empty,
                    stock.Part?.Name ?? "Unknown part",
                    stock.Part?.Category?.Name ?? "Uncategorized",
                    stock.Part?.Unit ?? string.Empty,
                    stock.QuantityOnHand,
                    stock.ReorderLevel,
                    shortfall,
                    suggested,
                    onOrderQuantity,
                    lines,
                    waitingQuantity,
                    canRequest && !covered);
            })
            .ToList();
    }

    private static async Task<Dictionary<(int BranchId, int PartId), List<LowStockOnOrderLine>>>
        LoadOnOrderLinesAsync(
            AppDbContext dbContext,
            IReadOnlyList<int> partIds,
            IReadOnlyList<int> branchIds,
            CancellationToken cancellationToken)
    {
        var items = await (
            from item in dbContext.PurchaseOrderItems.AsNoTracking()
            join order in dbContext.PurchaseOrders.AsNoTracking()
                on item.PurchaseOrderId equals order.Id
            where item.PartId != null &&
                !item.IsDeleted &&
                !order.IsDeleted &&
                branchIds.Contains(order.BranchId) &&
                partIds.Contains(item.PartId!.Value) &&
                OpenPurchaseOrderStatuses.Contains(order.Status) &&
                item.QuantityOrdered > item.QuantityReceived
            select new
            {
                order.BranchId,
                PartId = item.PartId!.Value,
                order.PoNumber,
                order.Status,
                Quantity = item.QuantityOrdered - item.QuantityReceived
            }).ToListAsync(cancellationToken);

        return items
            .GroupBy(item => (item.BranchId, item.PartId))
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(item => item.PoNumber)
                    .Select(item => new LowStockOnOrderLine(
                        item.PoNumber,
                        item.Quantity,
                        item.Status,
                        item.Status.ToPurchaseOrderStatusText()))
                    .ToList());
    }

    private static async Task<Dictionary<(int BranchId, int PartId), int>> LoadWaitingQuantitiesAsync(
        AppDbContext dbContext,
        IReadOnlyList<int> partIds,
        IReadOnlyList<int> branchIds,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from line in dbContext.RepairOrderParts.AsNoTracking()
            join order in dbContext.RepairOrders.AsNoTracking()
                on line.RepairOrderId equals order.Id
            where line.PartId != null &&
                !line.IsDeleted &&
                !order.IsDeleted &&
                branchIds.Contains(order.BranchId) &&
                partIds.Contains(line.PartId!.Value) &&
                line.Status == (int)RepairOrderLineStatus.Approved &&
                line.QuantityIssued < line.Quantity &&
                WaitingRepairOrderStatuses.Contains(order.Status)
            select new
            {
                order.BranchId,
                PartId = line.PartId!.Value,
                Remaining = line.Quantity - line.QuantityIssued
            }).ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => (row.BranchId, row.PartId))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Remaining));
    }

    private bool CanRequestPurchase(bool canSelectBranch) =>
        !canSelectBranch && _currentUser.HasPermission(Permissions.PartsRequestPurchaseOrder);

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureViewer()
    {
        if (!_currentUser.HasPermission(Permissions.PartsView))
        {
            throw new UnauthorizedAccessException("You do not have permission to view stock levels.");
        }
    }
}
