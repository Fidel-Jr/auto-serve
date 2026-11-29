using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;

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

    public static readonly IReadOnlyList<StatusTransition> Transitions = new[]
    {
        new StatusTransition(
            RepairOrderStatus.PendingInspection,
            RepairOrderStatus.Diagnosing,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.Diagnosing,
            RepairOrderStatus.AwaitingEstimateApproval,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.AwaitingEstimateApproval,
            RepairOrderStatus.InProgress,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.AwaitingParts,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.AwaitingParts,
            RepairOrderStatus.InProgress,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.InProgress,
            RepairOrderStatus.Completed,
            OperationalRoles),
        new StatusTransition(
            RepairOrderStatus.PendingInspection,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.Diagnosing,
            RepairOrderStatus.Cancelled,
            OperationalRoles,
            RequiresReason: true),
        new StatusTransition(
            RepairOrderStatus.AwaitingEstimateApproval,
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

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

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

        if (transition.RequiresReason && remarks.Length == 0)
        {
            throw new InvalidOperationException(
                "Enter a reason for cancelling this repair order.");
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

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return repairOrder;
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

        if (from is RepairOrderStatus.Completed or RepairOrderStatus.Cancelled)
        {
            return $"{fromText} is a final status; no further status changes are allowed.";
        }

        return $"Moving a repair order from {fromText} to {Display(to)} is not allowed.";
    }
}
