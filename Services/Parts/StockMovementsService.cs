using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

public sealed record StockMovementFilter(
    int? BranchId,
    int? MovementType,
    string? Search,
    DateTime? FromDate,
    DateTime? ToDate,
    int Page,
    int PageSize);

public sealed record PendingStockAdjustmentFilter(
    int? BranchId,
    string? Search,
    int Page,
    int PageSize);

public sealed record StockBranchOption(
    int Id,
    string Name,
    string BranchCode,
    bool IsCurrent);

public sealed record StockMovementRow(
    int Id,
    string BranchName,
    string BranchCode,
    DateTime CreatedAt,
    int PartId,
    string PartNo,
    string PartName,
    string PartUnit,
    int MovementType,
    string MovementTypeText,
    int QuantityChange,
    int QuantityAfter,
    decimal? UnitCost,
    int ReferenceType,
    string ReferenceLabel,
    string? Reason,
    string PerformedByName,
    string? ApprovedByName)
{
    public bool IsIncrease => QuantityChange > 0;
}

public sealed record StockMovementPage(
    IReadOnlyList<StockMovementRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record PendingStockAdjustmentRow(
    int Id,
    string BranchName,
    string BranchCode,
    int PartId,
    string PartNo,
    string PartName,
    int MovementType,
    string MovementTypeText,
    int QuantityChange,
    decimal Amount,
    string Reason,
    string RequestedByName,
    DateTime CreatedAt);

public sealed record PendingStockAdjustmentPage(
    IReadOnlyList<PendingStockAdjustmentRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record StockMovementPartOption(
    int Id,
    string PartNo,
    string Name,
    string Unit,
    decimal CostPrice,
    int QuantityOnHand);

public sealed record StockReturnLineOption(
    int RepairOrderPartId,
    int RepairOrderId,
    string RoNumber,
    int PartId,
    string PartNo,
    string EntityDescription,
    int QuantityIssued,
    int QuantityReturned,
    int QuantityRemaining);

public sealed record StockMovementFormContext(
    string BranchName,
    string BranchCode,
    decimal StockAdjustmentThreshold,
    IReadOnlyList<StockMovementPartOption> Parts,
    IReadOnlyList<StockReturnLineOption> ReturnLines);

public sealed record StockMovementContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanPost,
    bool CanApprove,
    IReadOnlyList<StockBranchOption> Branches);

public sealed record PostStockMovementRequest(
    MovementType MovementType,
    int PartId,
    int Quantity,
    decimal? UnitCost = null,
    string? Reason = null,
    bool Increase = true,
    int? RepairOrderPartId = null);

public interface IStockMovementsService
{
    Task<StockMovementContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<StockMovementFormContext> GetFormContextAsync(CancellationToken cancellationToken = default);

    Task<StockMovementPage> GetMovementsAsync(
        StockMovementFilter filter,
        CancellationToken cancellationToken = default);

    Task<PendingStockAdjustmentPage> GetPendingAdjustmentsAsync(
        PendingStockAdjustmentFilter filter,
        CancellationToken cancellationToken = default);

    Task<StockPostingResult> PostAsync(
        PostStockMovementRequest request,
        CancellationToken cancellationToken = default);
}

public static class StockMovementText
{
    public static string MovementTypeLabel(int movementType) =>
        Enum.IsDefined(typeof(MovementType), movementType)
            ? (MovementType)movementType switch
            {
                global::AutoServe.Services.Parts.MovementType.StockIn => "Stock in",
                global::AutoServe.Services.Parts.MovementType.Issue => "Issue",
                global::AutoServe.Services.Parts.MovementType.Return => "Return",
                global::AutoServe.Services.Parts.MovementType.Damage => "Damage",
                global::AutoServe.Services.Parts.MovementType.Adjustment => "Adjustment",
                _ => "Unknown"
            }
            : "Unknown";

    public static string ReferenceTypeLabel(int referenceType) =>
        Enum.IsDefined(typeof(StockReferenceType), referenceType)
            ? (StockReferenceType)referenceType switch
            {
                global::AutoServe.Services.Parts.StockReferenceType.RepairOrderPart => "Repair order",
                global::AutoServe.Services.Parts.StockReferenceType.PurchaseOrderItem => "Purchase order",
                _ => "Manual"
            }
            : "Manual";
}

public sealed class StockMovementsService : IStockMovementsService
{
    private static readonly string[] PosterRoles =
    {
        RoleNames.InventoryStaff,
        RoleNames.BranchManager
    };

    private static readonly string[] ApproverRoles =
    {
        RoleNames.Administrator,
        "Owner"
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IStockService _stockService;

    public StockMovementsService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IStockService stockService)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _stockService = stockService;
    }

    public async Task<StockMovementContext> GetContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var branchId = RequireBranchId();
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var canPost = IsPoster();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(candidate => !candidate.IsDeleted)
                .OrderBy(candidate => candidate.Name)
                .Select(candidate => new StockBranchOption(
                    candidate.Id,
                    candidate.Name,
                    candidate.BranchCode,
                    candidate.Id == branchId))
                .ToListAsync(cancellationToken)
            : new List<StockBranchOption>
            {
                new(branch.Id, branch.Name, branch.BranchCode, true)
            };

        return new StockMovementContext(
            canSelectBranch ? "All branches" : branch.Name,
            canSelectBranch ? "ALL" : branch.BranchCode,
            canSelectBranch,
            canPost,
            IsApprover(),
            branches);
    }

    public async Task<StockMovementFormContext> GetFormContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsurePoster();

        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var parts = await dbContext.Parts
            .AsNoTracking()
            .Where(part => !part.IsDeleted && part.Status == PartStatus.Active)
            .OrderBy(part => part.PartNo)
            .Select(part => new
            {
                part.Id,
                part.PartNo,
                part.Name,
                part.Unit,
                part.CostPrice,
                QuantityOnHand = part.Stocks
                    .Where(stock => stock.BranchId == branchId && !stock.IsDeleted)
                    .Select(stock => (int?)stock.QuantityOnHand)
                    .FirstOrDefault() ?? 0
            })
            .ToListAsync(cancellationToken);

        var lines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(line => line.Part)
            .Include(line => line.RepairOrder)
            .Where(line =>
                !line.IsDeleted &&
                line.PartId != null &&
                line.QuantityIssued > 0 &&
                line.RepairOrder != null &&
                !line.RepairOrder.IsDeleted &&
                line.RepairOrder.BranchId == branchId &&
                line.RepairOrder.Status != (int)RepairOrderStatus.Declined &&
                line.RepairOrder.Status != (int)RepairOrderStatus.Cancelled &&
                line.RepairOrder.Status != (int)RepairOrderStatus.Completed)
            .OrderBy(line => line.RepairOrder!.RoNumber)
            .ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var lineIds = lines.Select(line => line.Id).ToList();

        var returned = lineIds.Count == 0
            ? new Dictionary<int, int>()
            : await dbContext.StockMovements
                .AsNoTracking()
                .Where(movement =>
                    movement.BranchId == branchId &&
                    movement.MovementType == (int)MovementType.Return &&
                    movement.ReferenceType == (int)StockReferenceType.RepairOrderPart &&
                    movement.ReferenceId != null &&
                    lineIds.Contains(movement.ReferenceId.Value))
                .GroupBy(movement => movement.ReferenceId!.Value)
                .Select(group => new
                {
                    LineId = group.Key,
                    Quantity = group.Sum(movement => movement.QuantityChange)
                })
                .ToDictionaryAsync(item => item.LineId, item => item.Quantity, cancellationToken);

        var returnLines = lines
            .Select(line =>
            {
                var returnedQuantity = returned.TryGetValue(line.Id, out var value) ? value : 0;
                return new StockReturnLineOption(
                    line.Id,
                    line.RepairOrderId,
                    line.RepairOrder?.RoNumber ?? string.Empty,
                    line.PartId!.Value,
                    line.Part?.PartNo ?? string.Empty,
                    line.Description,
                    line.QuantityIssued,
                    returnedQuantity,
                    Math.Max(0, line.QuantityIssued - returnedQuantity));
            })
            .Where(line => line.QuantityRemaining > 0)
            .ToList();

        return new StockMovementFormContext(
            branch.Name,
            branch.BranchCode,
            branch.StockAdjustmentThreshold,
            parts.Select(part => new StockMovementPartOption(
                part.Id,
                part.PartNo,
                part.Name,
                part.Unit,
                part.CostPrice,
                part.QuantityOnHand)).ToList(),
            returnLines);
    }

    public async Task<StockMovementPage> GetMovementsAsync(
        StockMovementFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var (branchId, _) = ResolveBranchScope(filter.BranchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.StockMovements
            .AsNoTracking()
            .Include(movement => movement.Part)
            .Include(movement => movement.Branch)
            .Include(movement => movement.PerformedByUser)
            .Include(movement => movement.ApprovedByUser)
            .AsQueryable();

        if (branchId is int scopedBranchId)
        {
            query = query.Where(movement => movement.BranchId == scopedBranchId);
        }

        if (filter.MovementType is int movementType)
        {
            query = query.Where(movement => movement.MovementType == movementType);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(movement =>
                EF.Functions.Like(movement.Part!.PartNo, pattern) ||
                EF.Functions.Like(movement.Part!.Name, pattern) ||
                EF.Functions.Like(movement.Part!.Description, pattern));
        }

        if (filter.FromDate is DateTime fromDate)
        {
            var start = ToUtcStartOfDay(fromDate);
            query = query.Where(movement => movement.CreatedAt >= start);
        }

        if (filter.ToDate is DateTime toDate)
        {
            var end = ToUtcStartOfDay(toDate.Date.AddDays(1));
            query = query.Where(movement => movement.CreatedAt < end);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var movements = await query
            .OrderByDescending(movement => movement.CreatedAt)
            .ThenByDescending(movement => movement.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var references = await GetReferencesAsync(
            dbContext,
            movements,
            cancellationToken);

        var items = movements
            .Select(movement => new StockMovementRow(
                movement.Id,
                movement.Branch?.Name ?? "Unknown branch",
                movement.Branch?.BranchCode ?? string.Empty,
                movement.CreatedAt,
                movement.PartId,
                movement.Part?.PartNo ?? string.Empty,
                movement.Part?.Name ?? "Unknown part",
                movement.Part?.Unit ?? string.Empty,
                movement.MovementType,
                StockMovementText.MovementTypeLabel(movement.MovementType),
                movement.QuantityChange,
                movement.QuantityAfter,
                movement.UnitCost,
                movement.ReferenceType,
                ReferenceLabel(movement.ReferenceType, movement.ReferenceId, references),
                movement.Reason,
                movement.PerformedByUser?.FullName ?? "Unknown user",
                movement.ApprovedByUser?.FullName))
            .ToList();

        return new StockMovementPage(items, totalCount, page, pageSize);
    }

    public async Task<PendingStockAdjustmentPage> GetPendingAdjustmentsAsync(
        PendingStockAdjustmentFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var (branchId, _) = ResolveBranchScope(filter.BranchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request =>
                request.RequestType == ApprovalRequestTypes.StockAdjustment &&
                request.Status == ApprovalRequestStatus.Pending)
            .Include(request => request.Branch)
            .Include(request => request.Part)
            .Include(request => request.RequestedByUser)
            .AsQueryable();

        if (branchId is int scopedBranchId)
        {
            query = query.Where(request => request.BranchId == scopedBranchId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(request =>
                EF.Functions.Like(request.Part!.PartNo, pattern) ||
                EF.Functions.Like(request.Part!.Name, pattern) ||
                EF.Functions.Like(request.Reason, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var requests = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = requests
            .Select(request => new PendingStockAdjustmentRow(
                request.Id,
                request.Branch?.Name ?? "Unknown branch",
                request.Branch?.BranchCode ?? string.Empty,
                request.PartId ?? 0,
                request.Part?.PartNo ?? string.Empty,
                request.Part?.Name ?? "Unknown part",
                request.MovementType ?? 0,
                StockMovementText.MovementTypeLabel(request.MovementType ?? 0),
                request.QuantityChange ?? 0,
                request.Amount,
                request.Reason,
                request.RequestedByUser?.FullName ?? "Unknown user",
                request.CreatedAt))
            .ToList();

        return new PendingStockAdjustmentPage(items, totalCount, page, pageSize);
    }

    public async Task<StockPostingResult> PostAsync(
        PostStockMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsurePoster();

        var branchId = RequireBranchId();
        var quantity = Math.Abs(request.Quantity);

        if (quantity == 0)
        {
            throw new InvalidOperationException("Enter a quantity greater than zero.");
        }

        var movementType = request.MovementType;

        if (movementType == MovementType.StockIn && string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InvalidOperationException("Enter a reason for the stock-in movement.");
        }

        EnsureMovementPermission(movementType);

        var referenceType = StockReferenceType.None;
        int? referenceId = null;

        if (movementType == MovementType.Return)
        {
            referenceType = StockReferenceType.RepairOrderPart;
            referenceId = request.RepairOrderPartId is > 0
                ? request.RepairOrderPartId.Value
                : throw new InvalidOperationException("Choose the issued part line being returned.");

            await ValidateReturnAsync(
                branchId,
                request.PartId,
                referenceId.Value,
                quantity,
                cancellationToken);
        }

        var quantityChange = movementType switch
        {
            MovementType.StockIn or MovementType.Return => quantity,
            MovementType.Damage => -quantity,
            MovementType.Adjustment => request.Increase ? quantity : -quantity,
            _ => throw new InvalidOperationException(
                $"Unknown stock movement type code {(int)movementType}.")
        };

        return await _stockService.PostAsync(
            new StockMovementRequest(
                branchId,
                request.PartId,
                movementType,
                quantityChange,
                referenceType,
                referenceId,
                request.Reason,
                movementType == MovementType.StockIn ? request.UnitCost : null),
            cancellationToken);
    }

    private async Task ValidateReturnAsync(
        int branchId,
        int partId,
        int repairOrderPartId,
        int quantity,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var line = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(candidate => candidate.RepairOrder)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == repairOrderPartId && !candidate.IsDeleted,
                cancellationToken)
            ?? throw new InvalidOperationException("The issued part line was not found.");

        if (line.RepairOrder is null || line.RepairOrder.BranchId != branchId)
        {
            throw new UnauthorizedAccessException(
                "You can only return parts issued by your branch.");
        }

        if (line.PartId != partId)
        {
            throw new InvalidOperationException(
                "The selected part does not match the issued part line.");
        }

        var returned = await dbContext.StockMovements
            .AsNoTracking()
            .Where(movement =>
                movement.BranchId == branchId &&
                movement.MovementType == (int)MovementType.Return &&
                movement.ReferenceType == (int)StockReferenceType.RepairOrderPart &&
                movement.ReferenceId == repairOrderPartId)
            .SumAsync(movement => (int?)movement.QuantityChange, cancellationToken)
            ?? 0;

        var remaining = line.QuantityIssued - returned;

        if (remaining <= 0)
        {
            throw new InvalidOperationException("This part line has already been fully returned.");
        }

        if (quantity > remaining)
        {
            throw new InvalidOperationException(
                $"You cannot return more than the issued quantity ({remaining} remaining).");
        }
    }

    private static async Task<Dictionary<int, string>> GetReferencesAsync(
        AppDbContext dbContext,
        IReadOnlyList<StockMovement> movements,
        CancellationToken cancellationToken)
    {
        var references = new Dictionary<int, string>();

        var repairOrderPartIds = movements
            .Where(movement => movement.ReferenceType == (int)StockReferenceType.RepairOrderPart &&
                movement.ReferenceId is > 0)
            .Select(movement => movement.ReferenceId!.Value)
            .Distinct()
            .ToList();

        if (repairOrderPartIds.Count > 0)
        {
            var lines = await dbContext.RepairOrderParts
                .AsNoTracking()
                .Include(line => line.RepairOrder)
                .Where(line => repairOrderPartIds.Contains(line.Id))
                .Select(line => new
                {
                    line.Id,
                    RoNumber = line.RepairOrder != null ? line.RepairOrder.RoNumber : null
                })
                .ToListAsync(cancellationToken);

            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line.RoNumber))
                {
                    references[line.Id] = line.RoNumber;
                }
            }
        }

        var purchaseOrderItemIds = movements
            .Where(movement => movement.ReferenceType == (int)StockReferenceType.PurchaseOrderItem &&
                movement.ReferenceId is > 0)
            .Select(movement => movement.ReferenceId!.Value)
            .Distinct()
            .ToList();

        if (purchaseOrderItemIds.Count > 0)
        {
            var items = await dbContext.PurchaseOrderItems
                .AsNoTracking()
                .Include(item => item.PurchaseOrder)
                .Where(item => purchaseOrderItemIds.Contains(item.Id))
                .Select(item => new
                {
                    item.Id,
                    PoNumber = item.PurchaseOrder != null ? item.PurchaseOrder.PoNumber : null
                })
                .ToListAsync(cancellationToken);

            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item.PoNumber))
                {
                    references[item.Id] = item.PoNumber;
                }
            }
        }

        return references;
    }

    private static string ReferenceLabel(
        int referenceType,
        int? referenceId,
        IReadOnlyDictionary<int, string> references)
    {
        if (referenceType == (int)StockReferenceType.None || referenceId is null)
        {
            return "Manual";
        }

        if (references.TryGetValue(referenceId.Value, out var label) &&
            !string.IsNullOrWhiteSpace(label))
        {
            return referenceType == (int)StockReferenceType.RepairOrderPart
                ? $"RO {label}"
                : $"PO {label}";
        }

        return referenceType == (int)StockReferenceType.RepairOrderPart
            ? $"RO line #{referenceId}"
            : $"PO item #{referenceId}";
    }

    private (int? BranchId, bool AllBranches) ResolveBranchScope(int? requestedBranchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return requestedBranchId is > 0
                ? (requestedBranchId, false)
                : (null, true);
        }

        return (RequireBranchId(), false);
    }

    private static DateTime ToUtcStartOfDay(DateTime date) =>
        DateTime.SpecifyKind(date.Date, DateTimeKind.Local).ToUniversalTime();

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureViewer() => _currentUser.EnsurePermission(Permissions.PartsView);

    private void EnsurePoster()
    {
        if (!IsPoster())
        {
            throw new UnauthorizedAccessException(
                "Only Inventory Staff or a Branch Manager can record stock movements.");
        }

        _currentUser.EnsurePermission(Permissions.PartsAdjustStock);
    }

    private void EnsureMovementPermission(MovementType movementType)
    {
        var permission = movementType switch
        {
            MovementType.StockIn => Permissions.PartsReceiveStock,
            MovementType.Return or MovementType.Issue => Permissions.PartsIssue,
            _ => Permissions.PartsAdjustStock
        };

        _currentUser.EnsurePermission(permission);
    }

    private bool IsPoster()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            PosterRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }

    private bool IsApprover()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            ApproverRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }
}

