using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Branch;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Branches;

public sealed record BranchListRow(
    int Id,
    string BranchCode,
    string Name,
    string Address,
    string ContactNumber,
    decimal StockAdjustmentThreshold,
    BranchStatus Status,
    int UserCount,
    int OpenRepairOrders,
    DateTime UpdatedAt);

public sealed record CreateBranchRequest(
    string BranchCode,
    string Name,
    string Address,
    string ContactNumber,
    decimal StockAdjustmentThreshold,
    BranchStatus Status);

public sealed record UpdateBranchRequest(
    int Id,
    string Name,
    string Address,
    string ContactNumber,
    decimal StockAdjustmentThreshold,
    BranchStatus Status);

public interface IBranchService
{
    Task<IReadOnlyList<BranchListRow>> GetBranchesAsync(
        string? search = null,
        BranchStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<BranchEntity?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<BranchEntity> CreateAsync(
        CreateBranchRequest request,
        CancellationToken cancellationToken = default);

    Task<BranchEntity> UpdateAsync(
        UpdateBranchRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class BranchService : IBranchService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public BranchService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<BranchListRow>> GetBranchesAsync(
        string? search = null,
        BranchStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.BranchesView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(b =>
                EF.Functions.Like(b.BranchCode, pattern) ||
                EF.Functions.Like(b.Name, pattern) ||
                EF.Functions.Like(b.Address, pattern));
        }

        if (status is not null)
        {
            query = query.Where(b => b.Status == status);
        }

        var branches = await query
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);

        var branchIds = branches.Select(b => b.Id).ToList();

        var userCounts = branchIds.Count == 0
            ? new Dictionary<int, int>()
            : await dbContext.Users
                .AsNoTracking()
                .Where(u => !u.IsDeleted && branchIds.Contains(u.BranchId))
                .GroupBy(u => u.BranchId)
                .Select(g => new { BranchId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BranchId, x => x.Count, cancellationToken);

        var closedStatuses = new[]
        {
            (int)RepairOrderStatus.Completed,
            (int)RepairOrderStatus.Cancelled,
            (int)RepairOrderStatus.Declined
        };

        var openRoCounts = branchIds.Count == 0
            ? new Dictionary<int, int>()
            : await dbContext.RepairOrders
                .AsNoTracking()
                .Where(ro => branchIds.Contains(ro.BranchId) && !closedStatuses.Contains(ro.Status))
                .GroupBy(ro => ro.BranchId)
                .Select(g => new { BranchId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BranchId, x => x.Count, cancellationToken);

        return branches.Select(b => new BranchListRow(
            b.Id,
            b.BranchCode,
            b.Name,
            b.Address,
            b.ContactNumber,
            b.StockAdjustmentThreshold,
            b.Status,
            userCounts.GetValueOrDefault(b.Id),
            openRoCounts.GetValueOrDefault(b.Id),
            b.UpdatedAt)).ToList();
    }

    public async Task<BranchEntity?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.BranchesView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, cancellationToken);
    }

    public async Task<BranchEntity> CreateAsync(
        CreateBranchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.BranchesCreate);

        var code = (request.BranchCode ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        var address = (request.Address ?? string.Empty).Trim();
        var contact = (request.ContactNumber ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(code) || code.Length > 10)
        {
            throw new InvalidOperationException("Branch code is required (max 10 characters).");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Branch name is required.");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new InvalidOperationException("Branch address is required.");
        }

        if (request.StockAdjustmentThreshold < 0)
        {
            throw new InvalidOperationException("Stock adjustment threshold cannot be negative.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var duplicate = await dbContext.Branches
            .IgnoreQueryFilters()
            .AnyAsync(b => b.BranchCode == code, cancellationToken);

        if (duplicate)
        {
            throw new InvalidOperationException($"Branch code '{code}' already exists.");
        }

        var now = DateTime.UtcNow;
        var branch = new BranchEntity
        {
            BranchCode = code,
            Name = name,
            Address = address,
            ContactNumber = contact,
            StockAdjustmentThreshold = request.StockAdjustmentThreshold,
            Status = request.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Branches.Add(branch);
        await dbContext.SaveChangesAsync(cancellationToken);

        var existingPartIds = await dbContext.Parts
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        if (existingPartIds.Count > 0)
        {
            var initialStocks = existingPartIds.Select(partId => new AutoServe.Entities.Part.PartStock
            {
                BranchId = branch.Id,
                PartId = partId,
                QuantityOnHand = 0,
                ReorderLevel = 0,
                CreatedAt = now,
                UpdatedAt = now
            });
            dbContext.PartStocks.AddRange(initialStocks);
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branch.Id,
            UserId = _currentUser.UserId,
            Action = "BranchCreated",
            TableName = "Branches",
            RecordId = branch.Id,
            RecordLabel = branch.BranchCode,
            Description = $"Created branch {branch.Name} ({branch.BranchCode}) with threshold \u20B1{branch.StockAdjustmentThreshold:N2}.",
            NewValues = $"{{\"BranchCode\":\"{branch.BranchCode}\",\"Name\":\"{branch.Name}\",\"StockAdjustmentThreshold\":{branch.StockAdjustmentThreshold}}}",
            CreatedAt = now
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return branch;
    }

    public async Task<BranchEntity> UpdateAsync(
        UpdateBranchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.BranchesEdit);

        var name = (request.Name ?? string.Empty).Trim();
        var address = (request.Address ?? string.Empty).Trim();
        var contact = (request.ContactNumber ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Branch name is required.");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new InvalidOperationException("Branch address is required.");
        }

        if (request.StockAdjustmentThreshold < 0)
        {
            throw new InvalidOperationException("Stock adjustment threshold cannot be negative.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .FirstOrDefaultAsync(b => b.Id == request.Id && !b.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Branch not found.");

        var oldValues = $"{{\"Name\":\"{branch.Name}\",\"StockAdjustmentThreshold\":{branch.StockAdjustmentThreshold},\"Status\":\"{branch.Status}\"}}";
        var now = DateTime.UtcNow;

        branch.Name = name;
        branch.Address = address;
        branch.ContactNumber = contact;
        branch.StockAdjustmentThreshold = request.StockAdjustmentThreshold;
        branch.Status = request.Status;
        branch.UpdatedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branch.Id,
            UserId = _currentUser.UserId,
            Action = "BranchUpdated",
            TableName = "Branches",
            RecordId = branch.Id,
            RecordLabel = branch.BranchCode,
            Description = $"Updated branch {branch.Name} ({branch.BranchCode}); threshold \u20B1{branch.StockAdjustmentThreshold:N2}.",
            OldValues = oldValues,
            NewValues = $"{{\"Name\":\"{branch.Name}\",\"StockAdjustmentThreshold\":{branch.StockAdjustmentThreshold},\"Status\":\"{branch.Status}\"}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return branch;
    }
}
