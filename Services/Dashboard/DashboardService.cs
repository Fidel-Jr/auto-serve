using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.Dashboard;

public sealed record FrontDeskStats(
    int OpenRepairOrders,
    int WaitingForJobCard,
    int EstimatesToPrice,
    int WaitingForCustomer,
    int WaitingOverThreeDays);

public sealed record FrontDeskItem(
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    string VehicleSummary,
    string TechnicianName,
    decimal? EstimateTotal,
    DateTime? SentAt,
    DateTime? FollowUpDate,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record FrontDeskStatusCount(int Status, string Label, int Count);

public sealed record FrontDeskActivity(
    string Kind,
    string Title,
    string Detail,
    DateTime CreatedAt);

public sealed record FrontDeskSection(
    IReadOnlyList<FrontDeskItem> Items,
    int Total);

public sealed record FrontDeskDashboard(
    string BranchName,
    string BranchCode,
    FrontDeskStats Stats,
    FrontDeskSection JobCardsToEncode,
    FrontDeskSection EstimatesToPrice,
    FrontDeskSection WaitingForCustomer,
    FrontDeskSection CustomerFollowUps,
    IReadOnlyList<FrontDeskStatusCount> OpenByStatus,
    IReadOnlyList<FrontDeskActivity> TodayActivity);

public interface IDashboardService
{
    Task<FrontDeskDashboard> GetFrontDeskAsync(CancellationToken cancellationToken = default);
}

public sealed class DashboardService : IDashboardService
{
    private const int AttentionLimit = 3;
    private const int ActivityLimit = 6;

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public DashboardService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<FrontDeskDashboard> GetFrontDeskAsync(
        CancellationToken cancellationToken = default)
    {
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == branchId, cancellationToken);

        var orders = await dbContext.RepairOrders
            .AsNoTracking()
            .Where(order =>
                order.BranchId == branchId &&
                order.Status != (int)RepairOrderStatus.Completed &&
                order.Status != (int)RepairOrderStatus.Cancelled &&
                order.Status != (int)RepairOrderStatus.Declined &&
                !dbContext.Invoices.Any(invoice => invoice.RepairOrderId == order.Id && !invoice.IsDeleted))
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .Include(order => order.Technician)
            .ToListAsync(cancellationToken);

        var orderIds = orders.Select(order => order.Id).ToList();

        var estimates = orderIds.Count == 0
            ? new List<EstimateSummary>()
            : (await dbContext.Estimates
                .AsNoTracking()
                .Where(estimate => orderIds.Contains(estimate.RepairOrderId))
                .Select(estimate => new EstimateSummary(
                    estimate.Id,
                    estimate.RepairOrderId,
                    estimate.VersionNo,
                    estimate.Status,
                    estimate.TotalAmount,
                    estimate.SentAt,
                    estimate.UpdatedAt))
                .ToListAsync(cancellationToken));

        var latestByOrder = estimates
            .GroupBy(estimate => estimate.RepairOrderId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderByDescending(estimate => estimate.VersionNo)
                    .ThenByDescending(estimate => estimate.Id)
                    .First());

        var latestIds = latestByOrder.Values.Select(estimate => estimate.Id).ToList();

        var followUps = latestIds.Count == 0
            ? new Dictionary<int, DateTime?>()
            : (await dbContext.EstimateApprovals
                .AsNoTracking()
                .Where(approval =>
                    latestIds.Contains(approval.EstimateId) &&
                    approval.FollowUpDate != null)
                .OrderByDescending(approval => approval.CreatedAt)
                .ThenByDescending(approval => approval.Id)
                .Select(approval => new { approval.EstimateId, approval.FollowUpDate })
                .ToListAsync(cancellationToken))
                .GroupBy(row => row.EstimateId)
                .ToDictionary(group => group.Key, group => group.First().FollowUpDate);

        var items = orders
            .Select(order =>
            {
                latestByOrder.TryGetValue(order.Id, out var estimate);

                return new FrontDeskOrderItem(order, estimate, BuildItem(order, estimate, followUps));
            })
            .ToList();

        var now = DateTime.UtcNow;

        var waitingForCustomer = items
            .Where(item => item.Order.Status == (int)RepairOrderStatus.EstimateSent)
            .OrderBy(item => item.Item.SentAt ?? item.Item.UpdatedAt)
            .ToList();

        var stats = new FrontDeskStats(
            items.Count,
            items.Count(item => item.Order.Status == (int)RepairOrderStatus.PendingInspection),
            items.Count(item => item.Order.Status == (int)RepairOrderStatus.AwaitingEstimate),
            items.Count(item => item.Order.Status == (int)RepairOrderStatus.EstimateSent),
            waitingForCustomer.Count(item =>
                item.Item.SentAt is { } sentAt &&
                now - AsUtc(sentAt) >= TimeSpan.FromDays(3)));

        var jobCardCandidates = items
            .Where(item =>
                item.Order.Status == (int)RepairOrderStatus.PendingInspection ||
                item.Order.Status == (int)RepairOrderStatus.Diagnosing)
            .OrderBy(item => item.Order.CreatedAt)
            .ThenBy(item => item.Order.Id)
            .ToList();

        var estimateCandidates = items
            .Where(item => item.Order.Status == (int)RepairOrderStatus.AwaitingEstimate)
            .OrderBy(item => item.Item.UpdatedAt)
            .ThenBy(item => item.Item.RepairOrderId)
            .ToList();

        var followUpCandidates = items
            .Where(item => item.Order.Status == (int)RepairOrderStatus.OnHold)
            .OrderBy(item => item.Item.FollowUpDate ?? DateTime.MaxValue)
            .ThenBy(item => item.Item.UpdatedAt)
            .ToList();

        var waitingCandidates = waitingForCustomer
            .Select(item => item.Item)
            .ToList();

        var openByStatus = new[]
        {
            (Status: RepairOrderStatus.PendingInspection, Label: "Pending Inspection"),
            (Status: RepairOrderStatus.AwaitingEstimate, Label: "Awaiting Estimate"),
            (Status: RepairOrderStatus.EstimateSent, Label: "Estimate Sent"),
            (Status: RepairOrderStatus.Approved, Label: "Approved"),
            (Status: RepairOrderStatus.OnHold, Label: "On Hold")
        }
        .Select(entry => new FrontDeskStatusCount(
            (int)entry.Status,
            entry.Label,
            items.Count(item => item.Order.Status == (int)entry.Status)))
        .ToList();

        var todayUtc = DateTime.UtcNow.Date;

        var auditEntries = await dbContext.AuditLogs
            .AsNoTracking()
            .Where(log => log.BranchId == branchId && log.CreatedAt >= todayUtc)
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Take(ActivityLimit)
            .ToListAsync(cancellationToken);

        return new FrontDeskDashboard(
            branch?.Name ?? "—",
            branch?.BranchCode ?? "—",
            stats,
            ToSection(jobCardCandidates.Select(item => item.Item).ToList()),
            ToSection(estimateCandidates.Select(item => item.Item).ToList()),
            ToSection(waitingCandidates),
            ToSection(followUpCandidates.Select(item => item.Item).ToList()),
            openByStatus,
            auditEntries.Select(MapActivity).ToList());
    }

    private static FrontDeskSection ToSection(IReadOnlyList<FrontDeskItem> items) =>
        new(items.Take(AttentionLimit).ToList(), items.Count);

    private static FrontDeskItem BuildItem(
        RepairOrder order,
        EstimateSummary? estimate,
        IReadOnlyDictionary<int, DateTime?> followUps)
    {
        var vehicle = order.Vehicle;
        var vehicleSummary = vehicle is null
            ? "Unknown vehicle"
            : string.Join(" · ",
                new[]
                {
                    vehicle.PlateNumber,
                    string.Join(" ", new[] { vehicle.Make, vehicle.Model }
                        .Where(value => !string.IsNullOrWhiteSpace(value)))
                }.Where(value => !string.IsNullOrWhiteSpace(value)));

        if (vehicle is { ModelYear: > 0 })
        {
            vehicleSummary = $"{vehicleSummary}, {vehicle.ModelYear}";
        }

        var technicianName = order.Technician is null
            ? "Unassigned"
            : $"{order.Technician.FirstName} {order.Technician.LastName}".Trim();

        var followUpDate = estimate is not null && followUps.TryGetValue(estimate.Id, out var date)
            ? date
            : null;

        return new FrontDeskItem(
            order.Id,
            order.RoNumber,
            order.Customer?.Name ?? "Unknown customer",
            vehicleSummary,
            technicianName,
            estimate?.TotalAmount,
            estimate?.SentAt,
            followUpDate,
            order.CreatedAt,
            estimate?.UpdatedAt ?? order.UpdatedAt);
    }

    private static FrontDeskActivity MapActivity(AuditLog log)
    {
        var (kind, title) = (log.TableName, log.Action) switch
        {
            ("RepairOrders", "Created") => ("neutral", $"New repair order {log.RecordLabel}"),
            ("RepairOrders", "StatusChanged") when log.NewValues?.Contains("\"Status\":8") == true =>
                ("warning", $"Job card encoded for {log.RecordLabel}"),
            ("RepairOrders", "StatusChanged") =>
                ("info", $"Repair order {log.RecordLabel} updated"),
            ("RepairOrders", "Updated") => ("warning", $"Repair order {log.RecordLabel} updated"),
            ("Estimates", "Sent") => ("info", $"Estimate {log.RecordLabel} sent"),
            ("Estimates", "CustomerDecisionRecorded") when log.Description.Contains("Declined") =>
                ("declined", $"Customer declined {log.RecordLabel}"),
            ("Estimates", "CustomerDecisionRecorded") when log.Description.Contains("Needs Time") =>
                ("warning", $"Customer needs time on {log.RecordLabel}"),
            ("Estimates", "CustomerDecisionRecorded") =>
                ("success", $"Customer approved {log.RecordLabel}"),
            ("Estimates", "Revised") => ("warning", $"Estimate {log.RecordLabel} revised"),
            ("Estimates", "Superseded") => ("neutral", $"Estimate {log.RecordLabel} superseded"),
            ("Estimates", "DiscardedDraft") => ("neutral", $"Draft {log.RecordLabel} discarded"),
            _ => ("neutral", $"{log.Action} {log.RecordLabel}")
        };

        return new FrontDeskActivity(kind, title.Trim(), log.Description, log.CreatedAt);
    }

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private sealed record EstimateSummary(
        int Id,
        int RepairOrderId,
        int VersionNo,
        int Status,
        decimal TotalAmount,
        DateTime? SentAt,
        DateTime UpdatedAt);

    private sealed record FrontDeskOrderItem(
        RepairOrder Order,
        EstimateSummary? Estimate,
        FrontDeskItem Item);
}
