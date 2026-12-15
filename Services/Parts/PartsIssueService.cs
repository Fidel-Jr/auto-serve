using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Technician;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

/// <summary>
/// The queue tabs shown on the Parts to issue page.
/// </summary>
public enum PartsIssueTab
{
    All = 0,
    Ready = 1,
    NeedsPurchase = 2
}

/// <summary>
/// The stock tag shown for a repair-order part line.
/// </summary>
public enum PartsIssueStockLevel
{
    InStock = 1,
    LowStock = 2,
    OutOfStock = 3,
    NotInCatalog = 4
}

public sealed record PartsIssueQueueFilter(
    string? Search = null,
    PartsIssueTab Tab = PartsIssueTab.All);

public sealed record PartsIssueTechnicianOption(
    int Id,
    string TechnicianNo,
    string FullName,
    bool IsActive);

public sealed record PartsIssueStats(
    int LinesToIssue,
    int ReadyToIssue,
    int NeedsPurchase,
    int PartsIssuedToday);

public sealed record PartsIssueQueueRow(
    int RepairOrderPartId,
    int RepairOrderId,
    string RoNumber,
    int RoStatus,
    string RoStatusText,
    string CustomerName,
    string VehiclePlate,
    int? PartId,
    string PartNo,
    string PartDescription,
    string PartMeta,
    bool IsSpecialOrder,
    int QuantityNeeded,
    int QuantityIssued,
    int QuantityRemaining,
    int BranchStock,
    int ReorderLevel,
    PartsIssueStockLevel StockLevel,
    string StockTag,
    string IssueStatus,
    int? DefaultTechnicianId,
    string TechnicianName)
{
    public bool CanIssue => PartId is not null && BranchStock > 0 && QuantityRemaining > 0;

    public bool NeedsPurchase => PartId is null || BranchStock <= 0;

    public bool NeedsPartLink => PartId is null;
}

public sealed record PartsIssueQueueContext(
    string BranchName,
    string BranchCode,
    PartsIssueStats Stats,
    IReadOnlyDictionary<PartsIssueTab, int> TabCounts,
    IReadOnlyList<PartsIssueQueueRow> Items,
    IReadOnlyList<PartsIssueTechnicianOption> Technicians);

public sealed record IssuePartRequest(
    int RepairOrderPartId,
    int Quantity,
    int TechnicianId,
    int ExpectedStockOnHand);

public sealed record PartsIssuedHistoryFilter(
    string? Search = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    int Page = 1,
    int PageSize = 20);

public sealed record PartsIssuedHistoryRow(
    int StockMovementId,
    DateTime IssuedAt,
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    string VehiclePlate,
    string PartNo,
    string PartDescription,
    int QuantityIssued,
    int QuantityAfter,
    string TechnicianName,
    string IssuedByName,
    string? Reason);

public sealed record PartsIssuedHistoryPage(
    IReadOnlyList<PartsIssuedHistoryRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

/// <summary>
/// Raised when the branch stock no longer matches what the page showed.
/// </summary>
public sealed class StockChangedException : InvalidOperationException
{
    public StockChangedException()
        : base("Stock changed, refresh")
    {
    }
}

public interface IPartsIssueService
{
    Task<PartsIssueQueueContext> GetQueueAsync(
        PartsIssueQueueFilter? filter = null,
        CancellationToken cancellationToken = default);

    Task<PartsIssueQueueRow?> GetLineAsync(
        int repairOrderPartId,
        CancellationToken cancellationToken = default);

    Task IssueAsync(
        IssuePartRequest request,
        CancellationToken cancellationToken = default);

    Task LinkPartAsync(
        int repairOrderPartId,
        int partId,
        CancellationToken cancellationToken = default);

    Task<PartsIssuedHistoryPage> GetIssuedHistoryAsync(
        PartsIssuedHistoryFilter? filter = null,
        CancellationToken cancellationToken = default);
}

public sealed class PartsIssueService : IPartsIssueService
{
    private static readonly string[] IssuerRoles =
    {
        RoleNames.InventoryStaff,
        RoleNames.BranchManager
    };

    private static readonly int[] IssueableRepairOrderStatuses =
    {
        (int)RepairOrderStatus.Approved,
        (int)RepairOrderStatus.InProgress,
        (int)RepairOrderStatus.AwaitingParts
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IStockService _stockService;
    private readonly IStatusWorkflowService _statusWorkflow;

    public PartsIssueService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IStockService stockService,
        IStatusWorkflowService statusWorkflow)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _stockService = stockService;
        _statusWorkflow = statusWorkflow;
    }

    public async Task<PartsIssueQueueContext> GetQueueAsync(
        PartsIssueQueueFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        filter ??= new PartsIssueQueueFilter();

        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var lines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(line => line.RepairOrder)!
                .ThenInclude(order => order!.Customer)
            .Include(line => line.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .Include(line => line.RepairOrder)!
                .ThenInclude(order => order!.Technician)
            .Include(line => line.Part)
                .ThenInclude(part => part!.Category)
            .Where(line =>
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved &&
                line.QuantityIssued < line.Quantity &&
                line.RepairOrder != null &&
                !line.RepairOrder.IsDeleted &&
                line.RepairOrder.BranchId == branchId &&
                IssueableRepairOrderStatuses.Contains(line.RepairOrder.Status))
            .OrderBy(line => line.RepairOrder!.RoNumber)
            .ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var partIds = lines
            .Where(line => line.PartId is not null)
            .Select(line => line.PartId!.Value)
            .Distinct()
            .ToList();

        var stocks = partIds.Count == 0
            ? new Dictionary<int, PartStock>()
            : await dbContext.PartStocks
                .AsNoTracking()
                .Where(stock => stock.BranchId == branchId && partIds.Contains(stock.PartId))
                .ToDictionaryAsync(stock => stock.PartId, cancellationToken);

        var technicians = await GetActiveTechniciansAsync(dbContext, branchId, cancellationToken);

        var allRows = lines.Select(line =>
        {
            var stock = line.PartId is not null && stocks.TryGetValue(line.PartId.Value, out var found)
                ? found
                : null;

            var branchStock = stock?.QuantityOnHand ?? 0;
            var reorderLevel = stock?.ReorderLevel ?? 0;
            var remaining = Math.Max(0, line.Quantity - line.QuantityIssued);
            var stockLevel = GetStockLevel(line.PartId, branchStock, reorderLevel);

            return new PartsIssueQueueRow(
                line.Id,
                line.RepairOrderId,
                line.RepairOrder?.RoNumber ?? string.Empty,
                line.RepairOrder?.Status ?? 0,
                line.RepairOrder?.Status.ToDisplayText() ?? "Unknown",
                line.RepairOrder?.Customer?.Name ?? "Unknown customer",
                line.RepairOrder?.Vehicle?.PlateNumber ?? "—",
                line.PartId,
                line.Part?.PartNo ?? "—",
                line.Description,
                GetPartMeta(line),
                line.IsSpecialOrder,
                line.Quantity,
                line.QuantityIssued,
                remaining,
                branchStock,
                reorderLevel,
                stockLevel,
                GetStockTag(stockLevel),
                GetIssueStatus(line),
                line.RepairOrder?.TechnicianId,
                TechnicianName(line.RepairOrder?.Technician) is { Length: > 0 } name
                    ? name
                    : "Unassigned");
        }).ToList();

        var issuedToday = await GetPartsIssuedTodayAsync(dbContext, branchId, cancellationToken);

        var stats = new PartsIssueStats(
            allRows.Count,
            allRows.Count(row => row.CanIssue),
            allRows.Count(row => row.NeedsPurchase),
            issuedToday);

        var tabCounts = new Dictionary<PartsIssueTab, int>
        {
            [PartsIssueTab.All] = allRows.Count,
            [PartsIssueTab.Ready] = allRows.Count(row => row.CanIssue),
            [PartsIssueTab.NeedsPurchase] = allRows.Count(row => row.NeedsPurchase)
        };

        var filtered = allRows.AsEnumerable();

        filtered = filter.Tab switch
        {
            PartsIssueTab.Ready => filtered.Where(row => row.CanIssue),
            PartsIssueTab.NeedsPurchase => filtered.Where(row => row.NeedsPurchase),
            _ => filtered
        };

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            filtered = filtered.Where(row =>
                Contains(row.RoNumber, term) ||
                Contains(row.CustomerName, term) ||
                Contains(row.VehiclePlate, term) ||
                Contains(row.PartDescription, term) ||
                Contains(row.PartNo, term));
        }

        return new PartsIssueQueueContext(
            branch.Name,
            branch.BranchCode,
            stats,
            tabCounts,
            filtered.ToList(),
            technicians);
    }

    public async Task<PartsIssueQueueRow?> GetLineAsync(
        int repairOrderPartId,
        CancellationToken cancellationToken = default)
    {
        var queue = await GetQueueAsync(
            new PartsIssueQueueFilter(),
            cancellationToken);

        return queue.Items.FirstOrDefault(row => row.RepairOrderPartId == repairOrderPartId);
    }

    public async Task<PartsIssuedHistoryPage> GetIssuedHistoryAsync(
        PartsIssuedHistoryFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.PartsIssue);
        filter ??= new PartsIssuedHistoryFilter();

        var branchId = RequireBranchId();
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query =
            from movement in dbContext.StockMovements.AsNoTracking()
            join line in dbContext.RepairOrderParts.AsNoTracking().IgnoreQueryFilters()
                on movement.ReferenceId equals line.Id
            where movement.BranchId == branchId &&
                  movement.MovementType == (int)MovementType.Issue &&
                  movement.ReferenceType == (int)StockReferenceType.RepairOrderPart
            select new
            {
                movement.Id,
                movement.CreatedAt,
                movement.QuantityChange,
                movement.QuantityAfter,
                movement.Reason,
                PartNo = movement.Part != null ? movement.Part.PartNo : "—",
                PartDescription = !string.IsNullOrWhiteSpace(line.Description)
                    ? line.Description
                    : (movement.Part != null ? movement.Part.Name : "—"),
                line.RepairOrderId,
                RoNumber = line.RepairOrder != null ? line.RepairOrder.RoNumber : "—",
                CustomerName = line.RepairOrder != null && line.RepairOrder.Customer != null
                    ? line.RepairOrder.Customer.Name
                    : "Unknown customer",
                VehiclePlate = line.RepairOrder != null && line.RepairOrder.Vehicle != null
                    ? line.RepairOrder.Vehicle.PlateNumber
                    : "—",
                TechnicianFirst = line.IssuedToTechnician != null ? line.IssuedToTechnician.FirstName : string.Empty,
                TechnicianLast = line.IssuedToTechnician != null ? line.IssuedToTechnician.LastName : string.Empty,
                IssuedByName = movement.PerformedByUser != null ? movement.PerformedByUser.FullName : "Staff"
            };

        if (filter.FromDate is DateTime fromDate)
        {
            var start = DateTime.SpecifyKind(fromDate.Date, DateTimeKind.Local).ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= start);
        }

        if (filter.ToDate is DateTime toDate)
        {
            var end = DateTime.SpecifyKind(toDate.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
            query = query.Where(x => x.CreatedAt < end);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";
            query = query.Where(x =>
                EF.Functions.Like(x.RoNumber, pattern) ||
                EF.Functions.Like(x.CustomerName, pattern) ||
                EF.Functions.Like(x.VehiclePlate, pattern) ||
                EF.Functions.Like(x.PartNo, pattern) ||
                EF.Functions.Like(x.PartDescription, pattern) ||
                EF.Functions.Like(x.TechnicianFirst, pattern) ||
                EF.Functions.Like(x.TechnicianLast, pattern) ||
                EF.Functions.Like(x.IssuedByName, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            var techName = $"{x.TechnicianFirst} {x.TechnicianLast}".Trim();
            return new PartsIssuedHistoryRow(
                x.Id,
                x.CreatedAt,
                x.RepairOrderId,
                x.RoNumber,
                x.CustomerName,
                x.VehiclePlate,
                x.PartNo,
                x.PartDescription,
                Math.Abs(x.QuantityChange),
                x.QuantityAfter,
                string.IsNullOrWhiteSpace(techName) ? "—" : techName,
                x.IssuedByName,
                x.Reason);
        }).ToList();

        return new PartsIssuedHistoryPage(items, totalCount, page, pageSize);
    }

    public async Task LinkPartAsync(
        int repairOrderPartId,
        int partId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.PartsIssue);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var line = await dbContext.RepairOrderParts
            .FirstOrDefaultAsync(p => p.Id == repairOrderPartId && !p.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Repair order part line not found.");

        var part = await dbContext.Parts
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == partId && !p.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Selected catalog part not found.");

        line.PartId = part.Id;
        line.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task IssueAsync(
        IssuePartRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = RequireUserId();
        var branchId = RequireBranchId();
        EnsureIssuer();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var line = await dbContext.RepairOrderParts
            .Include(candidate => candidate.RepairOrder)
            .Include(candidate => candidate.Part)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.RepairOrderPartId && !candidate.IsDeleted,
                cancellationToken)
            ?? throw new InvalidOperationException("The part line was not found.");

        var repairOrder = line.RepairOrder
            ?? throw new InvalidOperationException("The repair order was not found.");

        if (repairOrder.BranchId != branchId)
        {
            throw new UnauthorizedAccessException(
                "You can only issue parts for repair orders in your branch.");
        }

        if (!IssueableRepairOrderStatuses.Contains(repairOrder.Status))
        {
            throw new InvalidOperationException(
                "Parts can only be issued for approved, in-progress, or awaiting-parts repair orders.");
        }

        if (line.Status != (int)RepairOrderLineStatus.Approved)
        {
            throw new InvalidOperationException("Only customer-approved part lines can be issued.");
        }

        if (line.PartId is null)
        {
            throw new InvalidOperationException(
                "This special-order line is not linked to a catalog part yet.");
        }

        if (request.Quantity <= 0)
        {
            throw new InvalidOperationException("Enter a quantity greater than zero.");
        }

        var remaining = line.Quantity - line.QuantityIssued;

        if (remaining <= 0)
        {
            throw new InvalidOperationException("This part line has already been fully issued.");
        }

        if (request.Quantity > remaining)
        {
            throw new InvalidOperationException(
                $"You cannot issue more than the approved quantity ({remaining} remaining).");
        }

        var stock = await dbContext.PartStocks
            .FirstOrDefaultAsync(
                candidate => candidate.BranchId == branchId &&
                    candidate.PartId == line.PartId.Value,
                cancellationToken);

        var currentStock = stock?.QuantityOnHand ?? 0;

        if (request.ExpectedStockOnHand != currentStock)
        {
            throw new StockChangedException();
        }

        if (currentStock <= 0)
        {
            throw new InvalidOperationException(
                "This part is out of stock. Create a purchase request instead.");
        }

        if (request.Quantity > currentStock)
        {
            throw new InvalidOperationException(
                $"Only {currentStock} of this part are in stock.");
        }

        var technician = await dbContext.Technicians
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.TechnicianId &&
                    candidate.BranchId == branchId &&
                    candidate.Status == TechnicianStatus.Active &&
                    !candidate.IsDeleted,
                cancellationToken)
            ?? throw new InvalidOperationException(
                "Choose an active technician in your branch.");

        var posting = await _stockService.PostAsync(
            dbContext,
            new StockMovementRequest(
                branchId,
                line.PartId.Value,
                MovementType.Issue,
                request.Quantity,
                StockReferenceType.RepairOrderPart,
                line.Id,
                $"Issued to {TechnicianName(technician)} for {repairOrder.RoNumber}."),
            cancellationToken);

        if (posting.RequiresApproval || posting.Movement is null)
        {
            throw new InvalidOperationException(
                "This issue needs Branch Manager approval before it can be posted.");
        }

        var now = DateTime.UtcNow;

        line.QuantityIssued += request.Quantity;
        line.IssuedToTechnicianId = technician.Id;
        line.IssuedBy = userId;
        line.IssuedAt = now;
        line.UpdatedAt = now;

        await ResumeWorkIfPartsAreCompleteAsync(dbContext, line, repairOrder, cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Issue",
            TableName = "RepairOrderParts",
            RecordId = line.Id,
            RecordLabel = Truncate(repairOrder.RoNumber, 50),
            Description = Truncate(
                $"Issued {request.Quantity} x {line.Part?.PartNo ?? line.Description} " +
                $"to {TechnicianName(technician)} for {repairOrder.RoNumber}.",
                500),
            NewValues =
                $"{{\"QuantityIssued\":{line.QuantityIssued}," +
                $"\"IssuedToTechnicianId\":{technician.Id}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        line.StockMovementId = posting.Movement.Id;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// When an awaiting-parts repair order has every approved catalog part line fully
    /// issued, the work can continue, so the repair order returns to In Progress.
    /// </summary>
    private async Task ResumeWorkIfPartsAreCompleteAsync(
        AppDbContext dbContext,
        RepairOrderPart line,
        RepairOrder repairOrder,
        CancellationToken cancellationToken)
    {
        if (repairOrder.Status != (int)RepairOrderStatus.AwaitingParts ||
            line.QuantityIssued < line.Quantity)
        {
            return;
        }

        var anotherLinePending = await dbContext.RepairOrderParts
            .AsNoTracking()
            .AnyAsync(
                candidate =>
                    candidate.RepairOrderId == repairOrder.Id &&
                    candidate.Id != line.Id &&
                    !candidate.IsDeleted &&
                    candidate.PartId != null &&
                    candidate.Status == (int)RepairOrderLineStatus.Approved &&
                    candidate.QuantityIssued < candidate.Quantity,
                cancellationToken);

        if (anotherLinePending)
        {
            return;
        }

        await _statusWorkflow.ChangeStatusAsync(
            dbContext,
            new ChangeRepairOrderStatusRequest(
                repairOrder.Id,
                RepairOrderStatus.InProgress,
                "All approved parts issued; work resumed."),
            cancellationToken);
    }

    private static async Task<IReadOnlyList<PartsIssueTechnicianOption>> GetActiveTechniciansAsync(
        AppDbContext dbContext,
        int branchId,
        CancellationToken cancellationToken)
    {
        var technicians = await dbContext.Technicians
            .AsNoTracking()
            .Where(technician =>
                technician.BranchId == branchId &&
                technician.Status == TechnicianStatus.Active &&
                !technician.IsDeleted)
            .OrderBy(technician => technician.FirstName)
            .ThenBy(technician => technician.LastName)
            .ToListAsync(cancellationToken);

        return technicians
            .Select(technician => new PartsIssueTechnicianOption(
                technician.Id,
                technician.TechnicianNo,
                TechnicianName(technician),
                technician.Status == TechnicianStatus.Active))
            .ToList();
    }

    private static async Task<int> GetPartsIssuedTodayAsync(
        AppDbContext dbContext,
        int branchId,
        CancellationToken cancellationToken)
    {
        var localNow = DateTime.Now;
        var startLocal = localNow.Date;
        var endLocal = startLocal.AddDays(1);
        var startUtc = startLocal.ToUniversalTime();
        var endUtc = endLocal.ToUniversalTime();

        return await dbContext.StockMovements
            .AsNoTracking()
            .Where(movement =>
                movement.BranchId == branchId &&
                movement.MovementType == (int)MovementType.Issue &&
                movement.ReferenceType == (int)StockReferenceType.RepairOrderPart &&
                movement.CreatedAt >= startUtc &&
                movement.CreatedAt < endUtc)
            .SumAsync(movement => (int?)Math.Abs(movement.QuantityChange), cancellationToken)
            ?? 0;
    }

    private static PartsIssueStockLevel GetStockLevel(
        int? partId,
        int quantityOnHand,
        int reorderLevel)
    {
        if (partId is null)
        {
            return PartsIssueStockLevel.NotInCatalog;
        }

        if (quantityOnHand <= 0)
        {
            return PartsIssueStockLevel.OutOfStock;
        }

        return quantityOnHand <= reorderLevel
            ? PartsIssueStockLevel.LowStock
            : PartsIssueStockLevel.InStock;
    }

    private static string GetStockTag(PartsIssueStockLevel level) => level switch
    {
        PartsIssueStockLevel.InStock => "In stock",
        PartsIssueStockLevel.LowStock => "Low stock",
        PartsIssueStockLevel.OutOfStock => "Out of stock",
        _ => "Not in catalog"
    };

    private static string GetPartMeta(RepairOrderPart line)
    {
        if (line.PartId is null)
        {
            return "Special order";
        }

        var category = line.Part?.Category?.Name;
        var brand = line.Part?.Brand;

        return string.Join(
            " · ",
            new[] { line.Part?.PartNo, category, brand }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string GetIssueStatus(RepairOrderPart line)
    {
        if (line.QuantityIssued <= 0)
        {
            return "Not issued";
        }

        return line.QuantityIssued >= line.Quantity
            ? "Issued"
            : $"Partially issued ({line.QuantityIssued} of {line.Quantity})";
    }

    private static string TechnicianName(Technician? technician) =>
        technician is null
            ? string.Empty
            : $"{technician.FirstName} {technician.LastName}".Trim();

    private static bool Contains(string? value, string term) =>
        value is not null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureIssuer()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !IssuerRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only Inventory Staff or a Branch Manager can issue parts.");
        }

        _currentUser.EnsurePermission(Permissions.PartsIssue);
    }
}
