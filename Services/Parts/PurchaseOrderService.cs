using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using PurchaseOrderEntity = AutoServe.Entities.Part.PurchaseOrder;

namespace AutoServe.Services.Parts;

public sealed record PurchaseOrderBranchOption(
    int Id,
    string Name,
    string BranchCode,
    bool IsCurrent);

public sealed record PurchaseOrderContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanCreate,
    bool CanApprove,
    IReadOnlyList<PurchaseOrderBranchOption> Branches);

public sealed record PurchaseOrderStats(
    int Total,
    int PendingApproval,
    int Open,
    int Received);

public sealed record PurchaseOrderListFilter(
    int? BranchId,
    int? Status,
    string? Search,
    int Page,
    int PageSize);

public sealed record PurchaseOrderListRow(
    int Id,
    string PoNumber,
    string BranchName,
    string BranchCode,
    string SupplierName,
    string? RepairOrderNumber,
    int ItemCount,
    decimal TotalCost,
    int Status,
    string StatusText,
    DateTime? OrderDate,
    DateTime? ExpectedDate,
    DateTime? ReceivedDate,
    DateTime CreatedAt);

public sealed record PurchaseOrderListPage(
    IReadOnlyList<PurchaseOrderListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record PurchaseOrderSupplierOption(
    int Id,
    string Name,
    string ContactPerson);

public sealed record PurchaseOrderPartOption(
    int Id,
    string PartNo,
    string Name,
    string Unit,
    decimal CostPrice,
    int? SupplierId,
    int QuantityOnHand);

public sealed record PurchaseOrderRepairOrderLineOption(
    int RepairOrderPartId,
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    string VehiclePlate,
    int PartId,
    string PartNo,
    string Description,
    int QuantityNeeded,
    int QuantityIssued,
    int QuantityRemaining);

public sealed record PurchaseOrderFormContext(
    string BranchName,
    string BranchCode,
    IReadOnlyList<PurchaseOrderSupplierOption> Suppliers,
    IReadOnlyList<PurchaseOrderPartOption> Parts,
    IReadOnlyList<PurchaseOrderRepairOrderLineOption> RepairOrderLines);

public sealed record PurchaseOrderCreateRequest(
    int SupplierId,
    int PartId,
    int? RepairOrderPartId,
    int QuantityOrdered,
    decimal UnitCost,
    DateTime? ExpectedDate,
    string? Notes);

public sealed record PurchaseOrderItemRow(
    int Id,
    int? PartId,
    string PartNo,
    string Description,
    int QuantityOrdered,
    int QuantityReceived,
    int QuantityRemaining,
    decimal UnitCost,
    decimal LineTotal,
    string? RepairOrderNumber,
    int? RepairOrderId,
    bool PartsArrived);

public sealed record PurchaseOrderDetailView(
    int Id,
    string PoNumber,
    string BranchName,
    string BranchCode,
    string SupplierName,
    string SupplierContact,
    string? RepairOrderNumber,
    int? RepairOrderId,
    int Status,
    string StatusText,
    string CreatedByName,
    DateTime CreatedAt,
    DateTime? ApprovedAt,
    string? ApprovedByName,
    DateTime? OrderDate,
    DateTime? ExpectedDate,
    DateTime? ReceivedDate,
    decimal TotalCost,
    string? Notes,
    string? DecisionRemarks,
    IReadOnlyList<PurchaseOrderItemRow> Items,
    bool CanApprove,
    bool CanOrder,
    bool CanReceive);

public sealed record ReceivePurchaseOrderItem(int PurchaseOrderItemId, int Quantity);

public interface IPurchaseOrderService
{
    Task<PurchaseOrderContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<PurchaseOrderStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderListPage> GetPageAsync(
        PurchaseOrderListFilter filter,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderFormContext> GetFormContextAsync(
        CancellationToken cancellationToken = default);

    Task<int> CreateAsync(
        PurchaseOrderCreateRequest request,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderDetailView?> GetDetailAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task ApproveAsync(
        int id,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task RejectAsync(
        int id,
        string reason,
        CancellationToken cancellationToken = default);

    Task MarkOrderedAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task ReceiveAsync(
        int id,
        IReadOnlyList<ReceivePurchaseOrderItem> items,
        CancellationToken cancellationToken = default);
}

public sealed class PurchaseOrderService : IPurchaseOrderService
{
    private static readonly string[] RequesterRoles =
    {
        RoleNames.InventoryStaff,
        RoleNames.BranchManager
    };

    private static readonly string[] ReceiverRoles =
    {
        RoleNames.InventoryStaff,
        RoleNames.BranchManager
    };

    private static readonly string[] ApproverRoles =
    {
        RoleNames.BranchManager
    };

    private static readonly int[] RequestableRepairOrderStatuses =
    {
        (int)RepairOrderStatus.Approved,
        (int)RepairOrderStatus.InProgress,
        (int)RepairOrderStatus.AwaitingParts
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly IStockService _stockService;

    public PurchaseOrderService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IDocumentNumberService documentNumbers,
        IStockService stockService)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _documentNumbers = documentNumbers;
        _stockService = stockService;
    }

    public async Task<PurchaseOrderContext> GetContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var branchId = RequireBranchId();
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);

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
                .Select(candidate => new PurchaseOrderBranchOption(
                    candidate.Id,
                    candidate.Name,
                    candidate.BranchCode,
                    candidate.Id == branchId))
                .ToListAsync(cancellationToken)
            : new List<PurchaseOrderBranchOption>
            {
                new(branch.Id, branch.Name, branch.BranchCode, true)
            };

        return new PurchaseOrderContext(
            canSelectBranch ? "All branches" : branch.Name,
            canSelectBranch ? "ALL" : branch.BranchCode,
            canSelectBranch,
            IsRequester(),
            IsApprover(),
            branches);
    }

    public async Task<PurchaseOrderStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var (scopedBranchId, _) = ResolveBranchScope(branchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.PurchaseOrders.AsNoTracking().AsQueryable();

        if (scopedBranchId is int id)
        {
            query = query.Where(order => order.BranchId == id);
        }

        var total = await query.CountAsync(cancellationToken);
        var pending = await query.CountAsync(
            order => order.Status == (int)PurchaseOrderStatus.PendingApproval,
            cancellationToken);
        var open = await query.CountAsync(
            order => order.Status == (int)PurchaseOrderStatus.Approved ||
                order.Status == (int)PurchaseOrderStatus.Ordered ||
                order.Status == (int)PurchaseOrderStatus.PartiallyReceived,
            cancellationToken);
        var received = await query.CountAsync(
            order => order.Status == (int)PurchaseOrderStatus.Received,
            cancellationToken);

        return new PurchaseOrderStats(total, pending, open, received);
    }

    public async Task<PurchaseOrderListPage> GetPageAsync(
        PurchaseOrderListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var (branchId, _) = ResolveBranchScope(filter.BranchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.PurchaseOrders
            .AsNoTracking()
            .Include(order => order.Branch)
            .Include(order => order.Supplier)
            .Include(order => order.RepairOrder)
            .Include(order => order.Items)
            .AsQueryable();

        if (branchId is int scopedBranchId)
        {
            query = query.Where(order => order.BranchId == scopedBranchId);
        }

        if (filter.Status is int status)
        {
            query = query.Where(order => order.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(order =>
                EF.Functions.Like(order.PoNumber, pattern) ||
                EF.Functions.Like(order.Supplier!.Name, pattern) ||
                EF.Functions.Like(order.Notes!, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var orders = await query
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = orders
            .Select(order => new PurchaseOrderListRow(
                order.Id,
                order.PoNumber,
                order.Branch?.Name ?? "Unknown branch",
                order.Branch?.BranchCode ?? string.Empty,
                order.Supplier?.Name ?? "Unknown supplier",
                order.RepairOrder?.RoNumber,
                order.Items.Count,
                order.TotalCost,
                order.Status,
                order.Status.ToPurchaseOrderStatusText(),
                order.OrderDate,
                order.ExpectedDate,
                order.ReceivedDate,
                order.CreatedAt))
            .ToList();

        return new PurchaseOrderListPage(items, totalCount, page, pageSize);
    }

    public async Task<PurchaseOrderFormContext> GetFormContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureRequester();

        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var suppliers = await dbContext.Suppliers
            .AsNoTracking()
            .Where(supplier => supplier.Status == SupplierStatus.Active)
            .OrderBy(supplier => supplier.Name)
            .Select(supplier => new PurchaseOrderSupplierOption(
                supplier.Id,
                supplier.Name,
                supplier.ContactPerson))
            .ToListAsync(cancellationToken);

        var parts = await dbContext.Parts
            .AsNoTracking()
            .Where(part => part.Status == PartStatus.Active)
            .OrderBy(part => part.PartNo)
            .Select(part => new PurchaseOrderPartOption(
                part.Id,
                part.PartNo,
                part.Name,
                part.Unit,
                part.CostPrice,
                part.SupplierId,
                part.Stocks
                    .Where(stock => stock.BranchId == branchId && !stock.IsDeleted)
                    .Select(stock => (int?)stock.QuantityOnHand)
                    .FirstOrDefault() ?? 0))
            .ToListAsync(cancellationToken);

        var lines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(line => line.Part)
            .Include(line => line.RepairOrder)!
                .ThenInclude(order => order!.Customer)
            .Include(line => line.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .Where(line =>
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved &&
                line.QuantityIssued < line.Quantity &&
                line.RepairOrder != null &&
                !line.RepairOrder.IsDeleted &&
                line.RepairOrder.BranchId == branchId &&
                RequestableRepairOrderStatuses.Contains(line.RepairOrder.Status))
            .OrderBy(line => line.RepairOrder!.RoNumber)
            .ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var repairOrderLines = lines
            .Where(line => line.PartId is not null)
            .Select(line => new PurchaseOrderRepairOrderLineOption(
                line.Id,
                line.RepairOrderId,
                line.RepairOrder?.RoNumber ?? string.Empty,
                line.RepairOrder?.Customer?.Name ?? "Unknown customer",
                line.RepairOrder?.Vehicle?.PlateNumber ?? string.Empty,
                line.PartId!.Value,
                line.Part?.PartNo ?? string.Empty,
                line.Description,
                line.Quantity,
                line.QuantityIssued,
                Math.Max(0, line.Quantity - line.QuantityIssued)))
            .ToList();

        return new PurchaseOrderFormContext(
            branch.Name,
            branch.BranchCode,
            suppliers,
            parts,
            repairOrderLines);
    }

    public Task<int> CreateAsync(
        PurchaseOrderCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureRequester();

        return _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(request, cancellationToken),
            cancellationToken);
    }

    private async Task<int> CreateOnceAsync(
        PurchaseOrderCreateRequest request,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();
        var userId = RequireUserId();

        if (request.QuantityOrdered <= 0)
        {
            throw new InvalidOperationException("Enter a quantity greater than zero.");
        }

        if (request.UnitCost < 0)
        {
            throw new InvalidOperationException("The unit cost cannot be negative.");
        }

        var notes = NormalizeOptional(request.Notes, 255, "Notes");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var supplier = await dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.SupplierId &&
                    candidate.Status == SupplierStatus.Active,
                cancellationToken)
            ?? throw new InvalidOperationException("Choose an active supplier.");

        var part = await dbContext.Parts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.PartId && candidate.Status == PartStatus.Active,
                cancellationToken)
            ?? throw new InvalidOperationException("Choose an active part.");

        RepairOrderPart? repairOrderLine = null;

        if (request.RepairOrderPartId is > 0)
        {
            repairOrderLine = await dbContext.RepairOrderParts
                .Include(line => line.RepairOrder)
                .FirstOrDefaultAsync(
                    line => line.Id == request.RepairOrderPartId.Value && !line.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("The linked repair-order part line was not found.");

            if (repairOrderLine.RepairOrder is null ||
                repairOrderLine.RepairOrder.BranchId != branchId)
            {
                throw new UnauthorizedAccessException(
                    "You can only link purchase requests to repair orders in your branch.");
            }

            if (repairOrderLine.PartId is int linePartId && linePartId != part.Id)
            {
                throw new InvalidOperationException(
                    "The selected part does not match the linked repair-order part line.");
            }
        }

        var now = DateTime.UtcNow;
        var quantity = request.QuantityOrdered;
        var lineTotal = quantity * request.UnitCost;

        var canSelfApprove = _currentUser.HasPermission(Permissions.ApprovalsApprovePurchaseOrder);
        var order = new PurchaseOrderEntity
        {
            BranchId = branchId,
            PoNumber = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.PurchaseOrder, branchId, cancellationToken),
            SupplierId = supplier.Id,
            RepairOrderId = repairOrderLine?.RepairOrderId,
            Status = canSelfApprove
                ? (int)PurchaseOrderStatus.Approved
                : (int)PurchaseOrderStatus.PendingApproval,
            CreatedBy = userId,
            ExpectedDate = request.ExpectedDate?.Date,
            TotalCost = lineTotal,
            Notes = notes,
            CreatedAt = now,
            UpdatedAt = now
        };

        order.Items.Add(new PurchaseOrderItem
        {
            PartId = part.Id,
            RepairOrderPartId = repairOrderLine?.Id,
            Description = string.IsNullOrWhiteSpace(repairOrderLine?.Description)
                ? part.Name
                : Truncate(repairOrderLine!.Description, 255),
            QuantityOrdered = quantity,
            QuantityReceived = 0,
            UnitCost = request.UnitCost,
            LineTotal = lineTotal,
            CreatedAt = now,
            UpdatedAt = now
        });

        dbContext.PurchaseOrders.Add(order);

        if (repairOrderLine is not null && repairOrderLine.PartId is null)
        {
            repairOrderLine.PartId = part.Id;
            repairOrderLine.UpdatedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (!canSelfApprove)
        {
            dbContext.ApprovalRequests.Add(new ApprovalRequest
            {
                BranchId = branchId,
                RequestType = ApprovalRequestTypes.PurchaseOrder,
                ReferenceType = ApprovalReferenceTypes.PurchaseOrder,
                ReferenceId = order.Id,
                Amount = lineTotal,
                Reason = string.IsNullOrWhiteSpace(notes)
                    ? $"Purchase request {order.PoNumber}"
                    : notes!,
                RequestedBy = userId,
                Status = ApprovalRequestStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return order.Id;
    }

    public async Task<PurchaseOrderDetailView?> GetDetailAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var order = await dbContext.PurchaseOrders
            .AsNoTracking()
            .Include(candidate => candidate.Branch)
            .Include(candidate => candidate.Supplier)
            .Include(candidate => candidate.CreatedByUser)
            .Include(candidate => candidate.ApprovedByUser)
            .Include(candidate => candidate.RepairOrder)
            .Include(candidate => candidate.Items)!
                .ThenInclude(item => item.Part)
            .Include(candidate => candidate.Items)!
                .ThenInclude(item => item.RepairOrderPart)!
                    .ThenInclude(line => line!.RepairOrder)
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (!CanViewBranch(order.BranchId))
        {
            throw new UnauthorizedAccessException(
                "You can only view purchase orders for your branch.");
        }

        if (order.RepairOrder is not null && order.RepairOrder.IsDeleted)
        {
            order.RepairOrder = null;
        }

        var decision = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request =>
                request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
                request.ReferenceType == ApprovalReferenceTypes.PurchaseOrder &&
                request.ReferenceId == order.Id)
            .OrderByDescending(request => request.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var items = order.Items
            .OrderBy(item => item.Id)
            .Select(item => new PurchaseOrderItemRow(
                item.Id,
                item.PartId,
                item.Part?.PartNo ?? "—",
                item.Description,
                item.QuantityOrdered,
                item.QuantityReceived,
                Math.Max(0, item.QuantityOrdered - item.QuantityReceived),
                item.UnitCost,
                item.LineTotal,
                item.RepairOrderPart?.RepairOrder?.RoNumber,
                item.RepairOrderPart?.RepairOrderId,
                item.RepairOrderPart?.PartsArrivedAt is not null))
            .ToList();

        return new PurchaseOrderDetailView(
            order.Id,
            order.PoNumber,
            order.Branch?.Name ?? "Unknown branch",
            order.Branch?.BranchCode ?? string.Empty,
            order.Supplier?.Name ?? "Unknown supplier",
            order.Supplier?.ContactPerson ?? string.Empty,
            order.RepairOrder?.RoNumber
                ?? items.Select(item => item.RepairOrderNumber)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)),
            order.RepairOrderId
                ?? items.Select(item => item.RepairOrderId)
                    .FirstOrDefault(value => value is not null),
            order.Status,
            order.Status.ToPurchaseOrderStatusText(),
            order.CreatedByUser?.FullName ?? "Unknown user",
            order.CreatedAt,
            order.ApprovedAt,
            order.ApprovedByUser?.FullName,
            order.OrderDate,
            order.ExpectedDate,
            order.ReceivedDate,
            order.TotalCost,
            order.Notes,
            decision?.DecisionRemarks,
            items,
            order.Status == (int)PurchaseOrderStatus.PendingApproval && IsApprover(),
            order.Status == (int)PurchaseOrderStatus.Approved &&
                IsReceiver() &&
                _currentUser.HasPermission(Permissions.PartsMarkPurchaseOrderOrdered),
            order.Status.CanReceive() &&
                IsReceiver() &&
                _currentUser.HasPermission(Permissions.PartsReceiveStock));
    }

    public async Task ApproveAsync(
        int id,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var approverId = RequireUserId();
        EnsureApprover();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var order = await dbContext.PurchaseOrders
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The purchase order was not found.");

        EnsurePendingApproval(order);
        EnsureViewBranch(order.BranchId);

        var approval = await GetPendingApprovalAsync(dbContext, order.Id, cancellationToken);
        var selfApproved = approval is not null && approval.RequestedBy == approverId;

        var now = DateTime.UtcNow;
        var decisionRemarks = NormalizeOptional(remarks, 255, "Remarks");

        order.Status = (int)PurchaseOrderStatus.Approved;
        order.ApprovedBy = approverId;
        order.ApprovedAt = now;
        order.UpdatedAt = now;

        if (approval is not null)
        {
            approval.Status = ApprovalRequestStatus.Approved;
            approval.DecidedBy = approverId;
            approval.DecidedAt = now;
            approval.DecisionRemarks = decisionRemarks;
            approval.IsSelfApproved = selfApproved;
            approval.UpdatedAt = now;

            WriteDecisionAudit(dbContext, approval, approve: true, selfApproved, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RejectAsync(
        int id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var approverId = RequireUserId();
        EnsureApprover();

        var trimmedReason = NormalizeRequired(reason, 255, "Enter a reason for rejecting the request.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var order = await dbContext.PurchaseOrders
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The purchase order was not found.");

        EnsurePendingApproval(order);
        EnsureViewBranch(order.BranchId);

        var approval = await GetPendingApprovalAsync(dbContext, order.Id, cancellationToken);

        var now = DateTime.UtcNow;

        order.Status = (int)PurchaseOrderStatus.Rejected;
        order.UpdatedAt = now;

        if (approval is not null)
        {
            approval.Status = ApprovalRequestStatus.Rejected;
            approval.DecidedBy = approverId;
            approval.DecidedAt = now;
            approval.DecisionRemarks = trimmedReason;
            approval.IsSelfApproved = false;
            approval.UpdatedAt = now;

            WriteDecisionAudit(dbContext, approval, approve: false, selfApproved: false, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MarkOrderedAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        EnsureReceiver(Permissions.PartsMarkPurchaseOrderOrdered);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var order = await dbContext.PurchaseOrders
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The purchase order was not found.");

        EnsureViewBranch(order.BranchId);

        if (order.Status != (int)PurchaseOrderStatus.Approved)
        {
            throw new InvalidOperationException(
                "Only approved purchase orders can be marked as ordered.");
        }

        var now = DateTime.UtcNow;
        order.Status = (int)PurchaseOrderStatus.Ordered;
        order.OrderDate = now;
        order.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReceiveAsync(
        int id,
        IReadOnlyList<ReceivePurchaseOrderItem> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        EnsureReceiver(Permissions.PartsReceiveStock);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var order = await dbContext.PurchaseOrders
            .Include(candidate => candidate.Items)
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The purchase order was not found.");

        EnsureViewBranch(order.BranchId);

        if (!order.Status.CanReceive())
        {
            throw new InvalidOperationException(
                "Receive stock only after the purchase order has been marked as ordered.");
        }

        var requested = items
            .Where(item => item.Quantity > 0)
            .GroupBy(item => item.PurchaseOrderItemId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));

        if (requested.Count == 0)
        {
            throw new InvalidOperationException("Enter at least one quantity to receive.");
        }

        var now = DateTime.UtcNow;
        var itemsById = order.Items.ToDictionary(item => item.Id);
        var receivedLines = new HashSet<int>();

        foreach (var (itemId, quantity) in requested)
        {
            if (!itemsById.TryGetValue(itemId, out var item))
            {
                throw new InvalidOperationException(
                    $"Purchase order item #{itemId} does not belong to this order.");
            }

            var remaining = item.QuantityOrdered - item.QuantityReceived;

            if (quantity > remaining)
            {
                throw new InvalidOperationException(
                    $"You cannot receive more than the remaining {remaining} for {item.Description}.");
            }

            if (item.PartId is null)
            {
                throw new InvalidOperationException(
                    $"{item.Description} is not linked to a catalog part and cannot be received into stock.");
            }

            item.QuantityReceived += quantity;
            item.UpdatedAt = now;

            await _stockService.PostWithoutApprovalAsync(
                dbContext,
                new StockMovementRequest(
                    order.BranchId,
                    item.PartId.Value,
                    MovementType.StockIn,
                    quantity,
                    StockReferenceType.PurchaseOrderItem,
                    item.Id,
                    $"Received {quantity} x {item.Description} against {order.PoNumber}.",
                    item.UnitCost),
                order.ApprovedBy,
                cancellationToken);

            if (item.RepairOrderPartId is int lineId)
            {
                receivedLines.Add(lineId);
            }
        }

        if (receivedLines.Count > 0)
        {
            var lines = await dbContext.RepairOrderParts
                .Where(line => receivedLines.Contains(line.Id))
                .ToListAsync(cancellationToken);

            foreach (var line in lines)
            {
                line.PartsArrivedAt ??= now;
                line.UpdatedAt = now;
            }
        }

        var allReceived = order.Items.All(item => item.QuantityReceived >= item.QuantityOrdered);

        if (allReceived)
        {
            order.Status = (int)PurchaseOrderStatus.Received;
            order.ReceivedDate = now;
        }
        else
        {
            order.Status = (int)PurchaseOrderStatus.PartiallyReceived;
        }

        order.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<ApprovalRequest?> GetPendingApprovalAsync(
        AppDbContext dbContext,
        int purchaseOrderId,
        CancellationToken cancellationToken) =>
        await dbContext.ApprovalRequests
            .Where(request =>
                request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
                request.ReferenceType == ApprovalReferenceTypes.PurchaseOrder &&
                request.ReferenceId == purchaseOrderId &&
                request.Status == ApprovalRequestStatus.Pending)
            .OrderByDescending(request => request.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private static void EnsurePendingApproval(PurchaseOrderEntity order)
    {
        if (order.Status != (int)PurchaseOrderStatus.PendingApproval)
        {
            throw new InvalidOperationException("This purchase request has already been decided.");
        }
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

    private bool CanViewBranch(int branchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return true;
        }

        return RequireBranchId() == branchId;
    }

    private void EnsureViewBranch(int branchId)
    {
        if (!CanViewBranch(branchId))
        {
            throw new UnauthorizedAccessException(
                "You do not have access to purchase orders for this branch.");
        }
    }

    private static string? NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        if (trimmed is { Length: > 255 })
        {
            throw new InvalidOperationException(
                $"{fieldName} cannot be longer than {maxLength} characters.");
        }

        return trimmed;
    }

    private static string NormalizeRequired(string? value, int maxLength, string message)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new InvalidOperationException(message);
        }

        if (trimmed.Length > maxLength)
        {
            throw new InvalidOperationException(
                $"The reason cannot be longer than {maxLength} characters.");
        }

        return trimmed;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureViewer()
    {
        if (!_currentUser.HasPermission(Permissions.PartsPurchaseOrdersView) &&
            !_currentUser.HasPermission(Permissions.ApprovalsApprovePurchaseOrder) &&
            !_currentUser.HasPermission(Permissions.PartsRequestPurchaseOrder))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view purchase orders.");
        }
    }

    private void EnsureRequester()
    {
        if (!IsRequester())
        {
            throw new UnauthorizedAccessException(
                "Only Inventory Staff or a Branch Manager can create purchase requests.");
        }

        _currentUser.EnsurePermission(Permissions.PartsRequestPurchaseOrder);
    }

    private void EnsureReceiver(string permission)
    {
        if (!IsReceiver())
        {
            throw new UnauthorizedAccessException(
                "Only Inventory Staff or a Branch Manager can update purchase orders.");
        }

        _currentUser.EnsurePermission(permission);
    }

    private void EnsureApprover()
    {
        if (!IsApprover())
        {
            throw new UnauthorizedAccessException(
                "Only a Branch Manager can decide purchase requests.");
        }

        _currentUser.EnsurePermission(Permissions.ApprovalsApprovePurchaseOrder);
    }

    private void WriteDecisionAudit(
        AppDbContext dbContext,
        ApprovalRequest approval,
        bool approve,
        bool selfApproved,
        DateTime now)
    {
        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = approval.BranchId,
            UserId = _currentUser.UserId ?? 0,
            Action = approve ? (selfApproved ? "SelfApproved" : "Approved") : "Rejected",
            TableName = "ApprovalRequests",
            RecordId = approval.Id,
            RecordLabel = $"#{approval.Id}",
            Description = approve
                ? $"Purchase order request #{approval.Id} approved" +
                  (selfApproved ? " by the requester (self-approved)." : ".")
                : $"Purchase order request #{approval.Id} rejected.",
            NewValues = $"{{\"Status\":\"{(approve ? "Approved" : "Rejected")}\",\"IsSelfApproved\":{(selfApproved ? "true" : "false")},\"DecidedBy\":{approval.DecidedBy}}}",
            CreatedAt = now
        });
    }

    private bool IsRequester()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            RequesterRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }

    private bool IsReceiver()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            ReceiverRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }

    private bool IsApprover()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            ApproverRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }
}
