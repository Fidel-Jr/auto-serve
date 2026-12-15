using System.Data;
using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

public enum PartStockFilter
{
    All = 0,
    InStock = 1,
    LowStock = 2,
    OutOfStock = 3
}

public sealed record PartListFilter(
    int BranchId,
    string? Search,
    int? CategoryId,
    PartStockFilter? StockLevel,
    PartStatus? Status,
    int Page,
    int PageSize);

public sealed record PartCatalogStats(int Total, int LowStock, int OutOfStock, int Categories, decimal InventoryValuation);

public sealed record PartListRow(
    Part Part,
    string CategoryName,
    string? SupplierName,
    int QuantityOnHand,
    int ReorderLevel);

public sealed record PartPage(
    IReadOnlyList<PartListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record PartStockInput(int BranchId, int QuantityOnHand, int ReorderLevel);

public sealed record PartBranchStock(
    int BranchId,
    string BranchCode,
    string BranchName,
    int QuantityOnHand,
    int ReorderLevel,
    bool IsCurrentBranch);

public sealed record PartDetail(Part Part, IReadOnlyList<PartBranchStock> Stocks);

public sealed record PartCategoryRow(
    int Id,
    string Name,
    string Description,
    int PartCount,
    DateTime UpdatedAt);

public interface IPartsCatalogService
{
    Task<string> PeekNextPartNumberAsync(CancellationToken cancellationToken = default);

    Task<PartCatalogStats> GetStatsAsync(
        int branchId,
        CancellationToken cancellationToken = default);

    Task<PartPage> GetPageAsync(
        PartListFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PartCategory>> GetCategoriesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PartCategoryRow>> GetCategoryRecordsAsync(
        CancellationToken cancellationToken = default);

    Task<PartCategory?> GetCategoryAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Supplier>> GetSuppliersAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BranchEntity>> GetBranchesAsync(
        CancellationToken cancellationToken = default);

    Task<PartDetail?> GetDetailAsync(
        int id,
        int currentBranchId,
        CancellationToken cancellationToken = default);

    Task<Part?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<Part> CreateAsync(
        Part part,
        IReadOnlyList<PartStockInput> stocks,
        int branchId,
        bool canManageAllBranches,
        CancellationToken cancellationToken = default);

    Task<Part> UpdateAsync(
        int id,
        Part part,
        IReadOnlyList<PartStockInput> stocks,
        int branchId,
        bool canManageAllBranches,
        CancellationToken cancellationToken = default);

    Task<PartCategory> CreateCategoryAsync(
        string name,
        string? description,
        CancellationToken cancellationToken = default);

    Task<PartCategory> UpdateCategoryAsync(
        int id,
        string name,
        string? description,
        CancellationToken cancellationToken = default);
}

public sealed class PartsCatalogService : IPartsCatalogService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;
    private readonly IStockService _stockService;

    public PartsCatalogService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser,
        IStockService stockService)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
        _stockService = stockService;
    }

    public Task<string> PeekNextPartNumberAsync(CancellationToken cancellationToken = default) =>
        _documentNumbers.PeekNextAsync(DocumentTypes.Part, cancellationToken);

    public async Task<PartCatalogStats> GetStatsAsync(
        int branchId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var parts = dbContext.Parts.AsNoTracking();

        var total = await parts.CountAsync(cancellationToken);
        var lowStock = await parts.CountAsync(
            p => p.Stocks.Any(s =>
                s.BranchId == branchId &&
                s.QuantityOnHand > 0 &&
                s.QuantityOnHand <= s.ReorderLevel),
            cancellationToken);
        var outOfStock = await parts.CountAsync(
            p => !p.Stocks.Any(s => s.BranchId == branchId && s.QuantityOnHand > 0),
            cancellationToken);
        var categories = await dbContext.PartCategories
            .AsNoTracking()
            .CountAsync(cancellationToken);
        var inventoryValuation = await dbContext.PartStocks
            .AsNoTracking()
            .Where(s => s.BranchId == branchId && s.QuantityOnHand > 0 && !s.Part.IsDeleted)
            .SumAsync(s => (decimal?)(s.QuantityOnHand * s.Part.CostPrice), cancellationToken) ?? 0m;

        return new PartCatalogStats(total, lowStock, outOfStock, categories, inventoryValuation);
    }

    public async Task<PartPage> GetPageAsync(
        PartListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Parts
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Supplier)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(p =>
                EF.Functions.Like(p.Name, pattern) ||
                EF.Functions.Like(p.PartNo, pattern) ||
                EF.Functions.Like(p.Brand, pattern));
        }

        if (filter.CategoryId is > 0)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId);
        }

        if (filter.StockLevel is not null and not PartStockFilter.All)
        {
            query = filter.StockLevel switch
            {
                PartStockFilter.InStock =>
                    query.Where(p => p.Stocks.Any(s =>
                        s.BranchId == filter.BranchId &&
                        s.QuantityOnHand > s.ReorderLevel)),
                PartStockFilter.LowStock =>
                    query.Where(p => p.Stocks.Any(s =>
                        s.BranchId == filter.BranchId &&
                        s.QuantityOnHand > 0 &&
                        s.QuantityOnHand <= s.ReorderLevel)),
                PartStockFilter.OutOfStock =>
                    query.Where(p => !p.Stocks.Any(s =>
                        s.BranchId == filter.BranchId &&
                        s.QuantityOnHand > 0)),
                _ => query
            };
        }

        if (filter.Status is not null)
        {
            query = query.Where(p => p.Status == filter.Status);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var parts = await query
            .OrderBy(p => p.PartNo)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var partIds = parts.Select(p => p.Id).ToList();

        var stocks = await dbContext.PartStocks
            .AsNoTracking()
            .Where(s => s.BranchId == filter.BranchId && partIds.Contains(s.PartId))
            .ToDictionaryAsync(s => s.PartId, cancellationToken);

        var items = parts
            .Select(part =>
            {
                stocks.TryGetValue(part.Id, out var stock);

                return new PartListRow(
                    part,
                    part.Category?.Name ?? "Uncategorized",
                    part.Supplier?.Name,
                    stock?.QuantityOnHand ?? 0,
                    stock?.ReorderLevel ?? 0);
            })
            .ToList();

        return new PartPage(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<PartCategory>> GetCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.PartCategories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PartCategoryRow>> GetCategoryRecordsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await (
                from category in dbContext.PartCategories.AsNoTracking()
                join part in dbContext.Parts on category.Id equals part.CategoryId into parts
                orderby category.Name
                select new PartCategoryRow(
                    category.Id,
                    category.Name,
                    category.Description,
                    parts.Count(),
                    category.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<PartCategory?> GetCategoryAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.PartCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Supplier>> GetSuppliersAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Status == SupplierStatus.Active)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BranchEntity>> GetBranchesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Branches
            .AsNoTracking()
            .Where(b => b.Status == Entities.Branch.BranchStatus.Active)
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<PartDetail?> GetDetailAsync(
        int id,
        int currentBranchId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var part = await dbContext.Parts
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Supplier)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (part is null)
        {
            return null;
        }

        var branches = await dbContext.Branches
            .AsNoTracking()
            .Where(b => b.Status == Entities.Branch.BranchStatus.Active)
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);

        var stocks = await dbContext.PartStocks
            .AsNoTracking()
            .Where(s => s.PartId == id)
            .ToListAsync(cancellationToken);

        var byBranch = stocks.ToDictionary(s => s.BranchId);

        var rows = branches
            .Select(branch =>
            {
                byBranch.TryGetValue(branch.Id, out var stock);

                return new PartBranchStock(
                    branch.Id,
                    branch.BranchCode,
                    branch.Name,
                    stock?.QuantityOnHand ?? 0,
                    stock?.ReorderLevel ?? 0,
                    branch.Id == currentBranchId);
            })
            .ToList();

        return new PartDetail(part, rows);
    }

    public async Task<Part?> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Parts
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public Task<Part> CreateAsync(
        Part part,
        IReadOnlyList<PartStockInput> stocks,
        int branchId,
        bool canManageAllBranches,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(part);

        _currentUser.EnsurePermission(Permissions.PartsCreate);

        if (stocks.Any(stock => stock.QuantityOnHand > 0) &&
            !_currentUser.HasPermission(Permissions.PartsReceiveStock))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to post initial stock for a new part.");
        }

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        return _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(part, stocks, branchId, canManageAllBranches, cancellationToken),
            cancellationToken);
    }

    private async Task<Part> CreateOnceAsync(
        Part part,
        IReadOnlyList<PartStockInput> stocks,
        int branchId,
        bool canManageAllBranches,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var now = DateTime.UtcNow;

        var entity = new Part
        {
            PartNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Part, branchId, cancellationToken),
            CategoryId = part.CategoryId,
            Name = part.Name?.Trim() ?? string.Empty,
            Description = part.Description?.Trim() ?? string.Empty,
            Brand = part.Brand?.Trim() ?? string.Empty,
            Unit = part.Unit?.Trim() ?? string.Empty,
            CostPrice = part.CostPrice,
            SellingPrice = part.SellingPrice,
            SupplierId = part.SupplierId,
            Status = part.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Parts.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        var branchIds = await dbContext.Branches
            .Where(b => b.Status == Entities.Branch.BranchStatus.Active)
            .Select(b => b.Id)
            .ToListAsync(cancellationToken);

        var inputs = stocks
            .GroupBy(stock => stock.BranchId)
            .ToDictionary(group => group.Key, group => group.Last());

        var initialQuantities = new Dictionary<int, int>();

        foreach (var targetBranchId in branchIds)
        {
            var mayEdit = canManageAllBranches || targetBranchId == branchId;
            inputs.TryGetValue(targetBranchId, out var input);

            var quantity = mayEdit ? Math.Max(0, input?.QuantityOnHand ?? 0) : 0;

            if (quantity > 0)
            {
                initialQuantities[targetBranchId] = quantity;
            }

            await _stockService.ConfigureStockAsync(
                dbContext,
                targetBranchId,
                entity.Id,
                mayEdit ? Math.Max(0, input?.ReorderLevel ?? 0) : 0,
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var (targetBranchId, quantity) in initialQuantities)
        {
            await _stockService.PostAsync(
                dbContext,
                new StockMovementRequest(
                    targetBranchId,
                    entity.Id,
                    MovementType.StockIn,
                    quantity,
                    StockReferenceType.None,
                    null,
                    "Initial stock"),
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return entity;
    }

    public async Task<Part> UpdateAsync(
        int id,
        Part part,
        IReadOnlyList<PartStockInput> stocks,
        int branchId,
        bool canManageAllBranches,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(part);

        _currentUser.EnsurePermission(Permissions.PartsEdit);

        if (id <= 0)
        {
            throw new InvalidOperationException("A valid part is required.");
        }

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var entity = await dbContext.Parts
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The part no longer exists.");

        entity.CategoryId = part.CategoryId;
        entity.Name = part.Name?.Trim() ?? string.Empty;
        entity.Description = part.Description?.Trim() ?? string.Empty;
        entity.Brand = part.Brand?.Trim() ?? string.Empty;
        entity.Unit = part.Unit?.Trim() ?? string.Empty;
        entity.CostPrice = part.CostPrice;
        entity.SellingPrice = part.SellingPrice;
        entity.SupplierId = part.SupplierId;
        entity.Status = part.Status;
        entity.UpdatedAt = DateTime.UtcNow;

        var canChangeStock = _currentUser.HasPermission(Permissions.PartsReceiveStock)
            || _currentUser.HasPermission(Permissions.PartsAdjustStock);

        if (canChangeStock)
        {
            var branchIds = await dbContext.Branches
                .Where(b => b.Status == Entities.Branch.BranchStatus.Active)
                .Select(b => b.Id)
                .ToListAsync(cancellationToken);

            var existing = await dbContext.PartStocks
                .Where(s => s.PartId == id)
                .ToListAsync(cancellationToken);

            var byBranch = existing.ToDictionary(s => s.BranchId);
            var inputs = stocks
                .GroupBy(stock => stock.BranchId)
                .ToDictionary(group => group.Key, group => group.Last());
            var adjustments = new List<(int BranchId, int Delta)>();

            foreach (var targetBranchId in branchIds)
            {
                var mayEdit = canManageAllBranches || targetBranchId == branchId;

                if (!mayEdit)
                {
                    continue;
                }

                inputs.TryGetValue(targetBranchId, out var input);
                byBranch.TryGetValue(targetBranchId, out var stock);

                var currentQuantity = stock?.QuantityOnHand ?? 0;
                var targetQuantity = input is null
                    ? currentQuantity
                    : Math.Max(0, input.QuantityOnHand);

                if (targetQuantity != currentQuantity)
                {
                    adjustments.Add((targetBranchId, targetQuantity - currentQuantity));
                }

                await _stockService.ConfigureStockAsync(
                    dbContext,
                    targetBranchId,
                    id,
                    input is null
                        ? stock?.ReorderLevel ?? 0
                        : Math.Max(0, input.ReorderLevel),
                    cancellationToken);
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            foreach (var (targetBranchId, delta) in adjustments)
            {
                await _stockService.PostAsync(
                    dbContext,
                    new StockMovementRequest(
                        targetBranchId,
                        id,
                        MovementType.Adjustment,
                        delta,
                        StockReferenceType.None,
                        null,
                        "Catalog stock update"),
                    cancellationToken);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return entity;
    }

    public async Task<PartCategory> CreateCategoryAsync(
        string name,
        string? description,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.PartCategoriesCreate);

        var trimmed = NormalizeCategoryName(name);
        var normalizedDescription = NormalizeCategoryDescription(description);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        if (await dbContext.PartCategories
                .AsNoTracking()
                .AnyAsync(c => c.Name == trimmed, cancellationToken))
        {
            throw new InvalidOperationException($"A category named \"{trimmed}\" already exists.");
        }

        var now = DateTime.UtcNow;

        var entity = new PartCategory
        {
            Name = trimmed,
            Description = normalizedDescription,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.PartCategories.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    public async Task<PartCategory> UpdateCategoryAsync(
        int id,
        string name,
        string? description,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.PartCategoriesEdit);

        var trimmed = NormalizeCategoryName(name);
        var normalizedDescription = NormalizeCategoryDescription(description);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.PartCategories
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The category no longer exists.");

        if (await dbContext.PartCategories
                .AsNoTracking()
                .AnyAsync(c => c.Id != id && c.Name == trimmed, cancellationToken))
        {
            throw new InvalidOperationException($"A category named \"{trimmed}\" already exists.");
        }

        entity.Name = trimmed;
        entity.Description = normalizedDescription;
        entity.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    private static string NormalizeCategoryName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        return trimmed.Length switch
        {
            0 => throw new InvalidOperationException("Enter a category name."),
            > 100 => throw new InvalidOperationException(
                "Category names cannot be longer than 100 characters."),
            _ => trimmed
        };
    }

    private static string NormalizeCategoryDescription(string? description)
    {
        var trimmed = description?.Trim() ?? string.Empty;

        return trimmed.Length switch
        {
            > 255 => throw new InvalidOperationException(
                "Category descriptions cannot be longer than 255 characters."),
            _ => trimmed
        };
    }
}
