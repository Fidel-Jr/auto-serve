using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.RepairOrders;

public sealed record StatusTransition(
    RepairOrderStatus From,
    RepairOrderStatus To,
    IReadOnlyList<string> AllowedRoles,
    bool RequiresReason = false)
{
    public bool AllowsRole(string? roleName) =>
        roleName is not null &&
        AllowedRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
}

public sealed record ChangeRepairOrderStatusRequest(
    int RepairOrderId,
    RepairOrderStatus ToStatus,
    string? Remarks);

public interface IStatusWorkflowService
{
    IReadOnlyList<StatusTransition> GetTransitionsFrom(RepairOrderStatus status);

    Task<RepairOrder> ChangeStatusAsync(
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default);

    Task<RepairOrder> ChangeStatusAsync(
        AppDbContext dbContext,
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class StatusWorkflowService : IStatusWorkflowService
{
    private static readonly string[] OperationalRoles =
    {
        RoleNames.ServiceAdvisor,
        RoleNames.BranchManager
    };

    private static readonly string[] BlockedRoles =
    {
        RoleNames.Administrator,
        "Owner"
    };

    /// <summary>
    /// Parts issuing runs on the inventory side, so Inventory Staff can complete the
    /// automatic move back to In Progress once every approved part is issued.
    /// </summary>
    private static readonly string[] PartsResumeRoles =
    {
        RoleNames.ServiceAdvisor,
        RoleNames.BranchManager,
        RoleNames.InventoryStaff
    };

    public static readonly IReadOnlyList<StatusTransition> Transitions = new[]
    {
        new StatusTransition(
            RepairOrderStatus.PendingInspection,
            RepairOrderStatus.AwaitingEstimate,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.AwaitingEstimate,
            RepairOrderStatus.EstimateSent,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Approved,
            RepairOrderStatus.AwaitingEstimate,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Approved,
            RepairOrderStatus.InProgress,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Approved,
            RepairOrderStatus.AwaitingParts,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.EstimateSent,
            RepairOrderStatus.Approved,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.EstimateSent,
            RepairOrderStatus.Declined,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.EstimateSent,
            RepairOrderStatus.OnHold,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.OnHold,
            RepairOrderStatus.AwaitingEstimate,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.OnHold,
            RepairOrderStatus.EstimateSent,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.OnHold,
            RepairOrderStatus.Approved,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.OnHold,
            RepairOrderStatus.Declined,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.PendingInspection,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.AwaitingEstimate,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.EstimateSent,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.Approved,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.OnHold,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.PendingInspection,
            RepairOrderStatus.Diagnosing,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Diagnosing,
            RepairOrderStatus.AwaitingEstimate,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.AwaitingEstimate,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.AwaitingParts,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.AwaitingParts,
            RepairOrderStatus.InProgress,
            PartsResumeRoles),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.Completed,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Diagnosing,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.AwaitingParts,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true)
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public StatusWorkflowService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public IReadOnlyList<StatusTransition> GetTransitionsFrom(RepairOrderStatus status) =>
        Transitions.Where(transition => transition.From == status).ToList();

    public async Task<RepairOrder> ChangeStatusAsync(
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await ChangeStatusAsync(dbContext, request, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return repairOrder;
    }

    public async Task<RepairOrder> ChangeStatusAsync(
        AppDbContext dbContext,
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(request);

        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName))
        {
            throw new UnauthorizedAccessException(
                "Your account has no role assigned, so repair order statuses cannot be changed.");
        }

        if (BlockedRoles.Any(role =>
                string.Equals(role, roleName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException(
                $"The {roleName} role cannot change repair order statuses.");
        }

        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("The current user could not be identified.");

        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        if (!Enum.IsDefined(typeof(RepairOrderStatus), request.ToStatus))
        {
            throw new InvalidOperationException(
                $"Unknown repair order status code {(int)request.ToStatus}.");
        }

        var remarks = request.Remarks?.Trim() ?? string.Empty;

        if (remarks.Length > 255)
        {
            throw new InvalidOperationException("Remarks must be 255 characters or fewer.");
        }

        var repairOrder = await dbContext.RepairOrders
            .FirstOrDefaultAsync(order => order.Id == request.RepairOrderId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Repair order #{request.RepairOrderId} was not found.");

        if (repairOrder.BranchId != branchId)
        {
            throw new UnauthorizedAccessException(
                "You can only change the status of repair orders in your branch.");
        }

        var fromStatus = (RepairOrderStatus)repairOrder.Status;
        var transition = Transitions.FirstOrDefault(candidate =>
            candidate.From == fromStatus && candidate.To == request.ToStatus);

        if (transition is null)
        {
            throw new InvalidOperationException(
                DescribeBlockedMove(fromStatus, request.ToStatus));
        }

        if (!transition.AllowsRole(roleName))
        {
            throw new UnauthorizedAccessException(
                $"The {roleName} role cannot move a repair order from " +
                $"{Display(fromStatus)} to {Display(request.ToStatus)}.");
        }

        EnsureTransitionPermission(transition, roleName);

        if (transition.RequiresReason && remarks.Length == 0)
        {
            var reasonLabel = request.ToStatus == RepairOrderStatus.Declined
                ? "declining this estimate"
                : "cancelling this repair order";

            throw new InvalidOperationException($"Enter a reason for {reasonLabel}.");
        }

        var now = DateTime.UtcNow;

        repairOrder.Status = (int)request.ToStatus;
        repairOrder.UpdatedAt = now;

        if (request.ToStatus == RepairOrderStatus.Cancelled)
        {
            repairOrder.CancelReason = remarks;
        }

        if (request.ToStatus == RepairOrderStatus.Completed)
        {
            repairOrder.CompletedBy = userId;
            repairOrder.CompletedAt = now;
        }

        dbContext.RepairOrderStatusHistory.Add(new RepairOrderStatusHistory
        {
            RepairOrderId = repairOrder.Id,
            FromStatus = (int)fromStatus,
            ToStatus = (int)request.ToStatus,
            ChangedBy = userId,
            Remarks = remarks.Length == 0 ? null : remarks,
            CreatedAt = now
        });

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "StatusChanged",
            TableName = "RepairOrders",
            RecordId = repairOrder.Id,
            RecordLabel = repairOrder.RoNumber,
            Description = $"Status changed from {Display(fromStatus)} to {Display(request.ToStatus)}.",
            OldValues = $"{{\"Status\":{(int)fromStatus}}}",
            NewValues = $"{{\"Status\":{(int)request.ToStatus}}}",
            CreatedAt = now
        });

        return repairOrder;
    }

    private void EnsureTransitionPermission(
        StatusTransition transition,
        string roleName)
    {
        if (transition.To == RepairOrderStatus.Completed)
        {
            _currentUser.EnsurePermission(Permissions.RepairOrdersComplete);
            return;
        }

        if (transition.From == RepairOrderStatus.AwaitingParts &&
            transition.To == RepairOrderStatus.InProgress &&
            string.Equals(roleName, RoleNames.InventoryStaff, StringComparison.OrdinalIgnoreCase))
        {
            _currentUser.EnsurePermission(Permissions.PartsIssue);
            return;
        }

        _currentUser.EnsurePermission(Permissions.RepairOrdersRecordWork);
    }

    private static string Display(RepairOrderStatus status) =>
        ((int)status).ToDisplayText();

    private static string DescribeBlockedMove(RepairOrderStatus from, RepairOrderStatus to)
    {
        var fromText = Display(from);

        if (from == to)
        {
            return $"The repair order is already {fromText}.";
        }

        if (from is RepairOrderStatus.Completed or RepairOrderStatus.Cancelled or RepairOrderStatus.Declined)
        {
            return $"{fromText} is a final status; no further status changes are allowed.";
        }

        return $"Moving a repair order from {fromText} to {Display(to)} is not allowed.";
    }
}
