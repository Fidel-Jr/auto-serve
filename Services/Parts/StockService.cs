using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

/// <summary>
/// The signed direction of a stock movement.
/// </summary>
public enum MovementType
{
    StockIn = 1,
    Issue = 2,
    Return = 3,
    Damage = 4,
    Adjustment = 5
}

/// <summary>
/// The kind of record a stock movement came from.
/// </summary>
public enum StockReferenceType
{
    RepairOrderPart = 1,
    PurchaseOrderItem = 2,
    None = 3,
    PosSale = 4
}

public sealed record StockMovementRequest(
    int BranchId,
    int PartId,
    MovementType MovementType,
    int QuantityChange,
    StockReferenceType ReferenceType = StockReferenceType.None,
    int? ReferenceId = null,
    string? Reason = null,
    decimal? UnitCost = null);

public sealed record StockPostingResult(StockMovement? Movement, int? ApprovalRequestId)
{
    public bool RequiresApproval => Movement is null;
}

public interface IStockService
{
    /// <summary>
    /// Posts a stock movement. If its value is over the branch threshold, a pending
    /// stock adjustment request is created instead and nothing is posted yet.
    /// </summary>
    Task<StockPostingResult> PostAsync(
        StockMovementRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts a movement inside an existing database context and transaction.
    /// The caller is responsible for saving and committing.
    /// </summary>
    Task<StockPostingResult> PostAsync(
        AppDbContext dbContext,
        StockMovementRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts a movement inside an existing context and transaction without the
    /// branch threshold check. Used for stock that was already approved, such as
    /// receiving an approved purchase order.
    /// </summary>
    Task<StockPostingResult> PostWithoutApprovalAsync(
        AppDbContext dbContext,
        StockMovementRequest request,
        int? approvedBy = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the branch's stock row when it is missing and stores its reorder level.
    /// This never changes the quantity on hand.
    /// </summary>
    Task ConfigureStockAsync(
        AppDbContext dbContext,
        int branchId,
        int partId,
        int reorderLevel,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a pending stock adjustment request and posts the movement it holds.
    /// </summary>
    Task<StockMovement> ApproveAsync(
        int approvalRequestId,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Rejects a pending stock adjustment request without posting anything.
    /// </summary>
    Task RejectAsync(
        int approvalRequestId,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Corrects a movement by posting a new, opposite movement. The original is never changed.
    /// </summary>
    Task<StockPostingResult> ReverseAsync(
        int stockMovementId,
        string reason,
        CancellationToken cancellationToken = default);
}

public sealed class StockService : IStockService
{
    private static readonly string[] ApprovalRoles =
    {
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public StockService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<StockPostingResult> PostAsync(
        StockMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var performedBy = RequireUserId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var result = await PostInternalAsync(
            dbContext,
            request,
            performedBy,
            approvedBy: null,
            bypassApproval: false,
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return result;
    }

    public async Task<StockPostingResult> PostAsync(
        AppDbContext dbContext,
        StockMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(request);

        return await PostInternalAsync(
            dbContext,
            request,
            RequireUserId(),
            approvedBy: null,
            bypassApproval: false,
            cancellationToken);
    }

    public async Task<StockPostingResult> PostWithoutApprovalAsync(
        AppDbContext dbContext,
        StockMovementRequest request,
        int? approvedBy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(request);

        return await PostInternalAsync(
            dbContext,
            request,
            RequireUserId(),
            approvedBy,
            bypassApproval: true,
            cancellationToken);
    }

    public async Task ConfigureStockAsync(
        AppDbContext dbContext,
        int branchId,
        int partId,
        int reorderLevel,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        var now = DateTime.UtcNow;
        var stock = await dbContext.PartStocks
            .FirstOrDefaultAsync(
                candidate => candidate.BranchId == branchId && candidate.PartId == partId,
                cancellationToken);

        if (stock is null)
        {
            dbContext.PartStocks.Add(new PartStock
            {
                BranchId = branchId,
                PartId = partId,
                QuantityOnHand = 0,
                ReorderLevel = Math.Max(0, reorderLevel),
                CreatedAt = now,
                UpdatedAt = now
            });

            return;
        }

        stock.ReorderLevel = Math.Max(0, reorderLevel);
        stock.UpdatedAt = now;
    }

    public async Task<StockMovement> ApproveAsync(
        int approvalRequestId,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        var approverId = RequireUserId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var approval = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(request => request.Id == approvalRequestId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Approval request #{approvalRequestId} was not found.");

        EnsurePendingStockAdjustment(approval);
        EnsureApprover();
        EnsureSameBranch(approval);

        var selfApproved = approval.RequestedBy == approverId;
        var request = ToMovementRequest(approval);
        var now = DateTime.UtcNow;

        var result = await PostInternalAsync(
            dbContext,
            request,
            performedBy: approval.RequestedBy,
            approvedBy: approverId,
            bypassApproval: true,
            cancellationToken);

        var movement = result.Movement
            ?? throw new InvalidOperationException("The approved stock movement was not posted.");

        approval.Status = ApprovalRequestStatus.Approved;
        approval.DecidedBy = approverId;
        approval.DecidedAt = now;
        approval.DecisionRemarks = NormalizeRemarks(remarks);
        approval.IsSelfApproved = selfApproved;
        approval.UpdatedAt = now;

        WriteDecisionAudit(dbContext, approval, "StockAdjustment", approve: true, selfApproved, now);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return movement;
    }

    public async Task RejectAsync(
        int approvalRequestId,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        var approverId = RequireUserId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var approval = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(request => request.Id == approvalRequestId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Approval request #{approvalRequestId} was not found.");

        EnsurePendingStockAdjustment(approval);
        EnsureApprover();
        EnsureSameBranch(approval);

        var now = DateTime.UtcNow;

        approval.Status = ApprovalRequestStatus.Rejected;
        approval.DecidedBy = approverId;
        approval.DecidedAt = now;
        approval.DecisionRemarks = NormalizeRemarks(remarks);
        approval.IsSelfApproved = false;
        approval.UpdatedAt = now;

        WriteDecisionAudit(dbContext, approval, "StockAdjustment", approve: false, false, now);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<StockPostingResult> ReverseAsync(
        int stockMovementId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var trimmedReason = NormalizeReason(reason, "Enter a reason for reversing the stock movement.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var movement = await dbContext.StockMovements
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == stockMovementId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Stock movement #{stockMovementId} was not found.");

        return await PostAsync(
            new StockMovementRequest(
                movement.BranchId,
                movement.PartId,
                MovementType.Adjustment,
                -movement.QuantityChange,
                (StockReferenceType)movement.ReferenceType,
                movement.ReferenceId,
                trimmedReason),
            cancellationToken);
    }

    private async Task<StockPostingResult> PostInternalAsync(
        AppDbContext dbContext,
        StockMovementRequest request,
        int performedBy,
        int? approvedBy,
        bool bypassApproval,
        CancellationToken cancellationToken)
    {
        var quantityChange = NormalizeQuantityChange(request.MovementType, request.QuantityChange);
        var suppliedReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var referenceId = NormalizeReference(request.ReferenceType, request.ReferenceId);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.BranchId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Branch #{request.BranchId} was not found.");

        var part = await dbContext.Parts
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.PartId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Part #{request.PartId} was not found.");

        var stock = await dbContext.PartStocks
            .FirstOrDefaultAsync(
                candidate => candidate.BranchId == request.BranchId && candidate.PartId == request.PartId,
                cancellationToken);

        var now = DateTime.UtcNow;
        var currentQuantity = stock?.QuantityOnHand ?? 0;
        var unitCost = request.MovementType == MovementType.StockIn &&
            request.UnitCost is > 0
                ? request.UnitCost.Value
                : part.CostPrice;

        if (!bypassApproval)
        {
            var isDamageOrAdjustment = request.MovementType == MovementType.Damage ||
                request.MovementType == MovementType.Adjustment;

            if (isDamageOrAdjustment && !_currentUser.HasPermission(Permissions.ApprovalsApproveStockAdjustment))
            {
                var value = Math.Abs(quantityChange) * part.CostPrice;

                if (value > branch.StockAdjustmentThreshold)
                {
                    var approval = new ApprovalRequest
                    {
                        BranchId = request.BranchId,
                        RequestType = ApprovalRequestTypes.StockAdjustment,
                        ReferenceType = (int)request.ReferenceType,
                        ReferenceId = referenceId ?? 0,
                        PartId = request.PartId,
                        MovementType = (int)request.MovementType,
                        QuantityChange = quantityChange,
                        Amount = value,
                        Reason = suppliedReason
                            ?? $"{request.MovementType} of {Math.Abs(quantityChange)} x {part.PartNo}",
                        RequestedBy = performedBy,
                        Status = ApprovalRequestStatus.Pending,
                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    dbContext.ApprovalRequests.Add(approval);

                    // Save now so the caller can report the pending request's id.
                    await dbContext.SaveChangesAsync(cancellationToken);

                    return new StockPostingResult(null, approval.Id);
                }
            }
        }

        var reason = NormalizeMovementReason(request.MovementType, request.Reason);

        var newQuantity = currentQuantity + quantityChange;

        if (newQuantity < 0)
        {
            throw new InvalidOperationException(
                $"Posting this movement would take {part.PartNo} to {newQuantity} at " +
                $"{branch.BranchCode}; stock cannot go below zero (on hand: {currentQuantity}).");
        }

        if (stock is null)
        {
            stock = new PartStock
            {
                BranchId = request.BranchId,
                PartId = request.PartId,
                QuantityOnHand = 0,
                CreatedAt = now
            };

            dbContext.PartStocks.Add(stock);
        }

        stock.QuantityOnHand = newQuantity;
        stock.UpdatedAt = now;

        var movement = new StockMovement
        {
            BranchId = request.BranchId,
            PartId = request.PartId,
            MovementType = (int)request.MovementType,
            QuantityChange = quantityChange,
            QuantityAfter = newQuantity,
            UnitCost = unitCost,
            ReferenceType = (int)request.ReferenceType,
            ReferenceId = referenceId,
            Reason = reason,
            PerformedBy = performedBy,
            ApprovedBy = approvedBy,
            CreatedAt = now
        };

        dbContext.StockMovements.Add(movement);

        return new StockPostingResult(movement, null);
    }

    private static int NormalizeQuantityChange(MovementType movementType, int quantityChange)
    {
        if (!Enum.IsDefined(movementType))
        {
            throw new InvalidOperationException(
                $"Unknown stock movement type code {(int)movementType}.");
        }

        if (quantityChange == 0)
        {
            throw new InvalidOperationException("The quantity change cannot be zero.");
        }

        return movementType switch
        {
            MovementType.StockIn or MovementType.Return => Math.Abs(quantityChange),
            MovementType.Issue or MovementType.Damage => -Math.Abs(quantityChange),
            MovementType.Adjustment => quantityChange,
            _ => throw new InvalidOperationException(
                $"Unknown stock movement type code {(int)movementType}.")
        };
    }

    private static string? NormalizeMovementReason(MovementType movementType, string? reason)
    {
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (movementType is MovementType.Damage or MovementType.Adjustment && trimmed is null)
        {
            throw new InvalidOperationException(
                $"A reason is required for a {movementType.ToString().ToLowerInvariant()} movement.");
        }

        if (trimmed is { Length: > 255 })
        {
            throw new InvalidOperationException("The reason must be 255 characters or fewer.");
        }

        return trimmed;
    }

    private static int? NormalizeReference(StockReferenceType referenceType, int? referenceId)
    {
        if (!Enum.IsDefined(referenceType))
        {
            throw new InvalidOperationException(
                $"Unknown stock reference type code {(int)referenceType}.");
        }

        if (referenceType == StockReferenceType.None)
        {
            if (referenceId is > 0)
            {
                throw new InvalidOperationException(
                    "A manual movement cannot have a source record id.");
            }

            return null;
        }

        if (referenceId is null or <= 0)
        {
            throw new InvalidOperationException(
                $"A {referenceType} movement must reference its source record.");
        }

        return referenceId;
    }

    private static string NormalizeReason(string? reason, string message)
    {
        var trimmed = reason?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            throw new InvalidOperationException(message);
        }

        return trimmed;
    }

    private static string? NormalizeRemarks(string? remarks)
    {
        var trimmed = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        if (trimmed is { Length: > 255 })
        {
            throw new InvalidOperationException("Remarks must be 255 characters or fewer.");
        }

        return trimmed;
    }

    private static StockMovementRequest ToMovementRequest(ApprovalRequest approval)
    {
        if (approval.PartId is null ||
            approval.MovementType is null ||
            approval.QuantityChange is null)
        {
            throw new InvalidOperationException(
                $"Approval request #{approval.Id} does not carry a stock movement.");
        }

        return new StockMovementRequest(
            approval.BranchId,
            approval.PartId.Value,
            (MovementType)approval.MovementType.Value,
            approval.QuantityChange.Value,
            (StockReferenceType)approval.ReferenceType,
            approval.ReferenceId > 0 ? approval.ReferenceId : null,
            approval.Reason);
    }

    private static void EnsurePendingStockAdjustment(ApprovalRequest approval)
    {
        if (approval.RequestType != ApprovalRequestTypes.StockAdjustment)
        {
            throw new InvalidOperationException(
                $"Approval request #{approval.Id} is not a stock adjustment.");
        }

        if (approval.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException(
                $"Approval request #{approval.Id} has already been decided.");
        }
    }

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private void EnsureApprover()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !ApprovalRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Branch Manager can decide stock adjustment requests.");
        }

        _currentUser.EnsurePermission(Permissions.ApprovalsApproveStockAdjustment);
    }

    private void EnsureSameBranch(ApprovalRequest approval)
    {
        if (approval.BranchId != RequireBranchId())
        {
            throw new UnauthorizedAccessException(
                "You can only decide stock adjustments raised in your own branch.");
        }
    }

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void WriteDecisionAudit(
        AppDbContext dbContext,
        ApprovalRequest approval,
        string typeText,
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
                ? $"{typeText} request #{approval.Id} approved" +
                  (selfApproved ? " by the requester (self-approved)." : ".")
                : $"{typeText} request #{approval.Id} rejected.",
            NewValues = $"{{\"Status\":\"{(approve ? "Approved" : "Rejected")}\",\"IsSelfApproved\":{(selfApproved ? "true" : "false")},\"DecidedBy\":{approval.DecidedBy}}}",
            CreatedAt = now
        });
    }
}
