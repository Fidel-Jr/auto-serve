using System.Globalization;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Customer;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.RepairOrders;

public static class EstimatePolicy
{
    public const decimal VatRate = 12m;
    public const decimal DiscountApprovalPercent = 10m;
}

public static class ApprovalRequestTypes
{
    public const int EstimateDiscount = 1;
    public const int StockAdjustment = 2;
    public const int PurchaseOrder = 3;
    public const int POSDiscount = 4;
    public const int VoidInvoice = 5;
    public const int Refund = 6;
}

public static class ApprovalReferenceTypes
{
    public const int Estimate = 1;
    public const int PurchaseOrder = 2;
    public const int PosTransaction = 4;
    public const int Invoice = 5;
}

public static class RefundVoidAction
{
    public const int Void = 1;
    public const int Refund = 2;
}

public static class RefundVoidRecordType
{
    public const int Invoice = 1;
}

public static class ApprovalRequestStatus
{
    public const int Pending = 1;
    public const int Approved = 2;
    public const int Rejected = 3;
}

public sealed record EstimateLineView(
    int Id,
    bool IsLabor,
    string Description,
    bool IsCustomOrSpecial,
    decimal Quantity,
    decimal? UnitPrice,
    decimal? LineTotal,
    bool NeedsPricing,
    int Status,
    int? ServiceId = null,
    int? PartId = null,
    decimal? CatalogPrice = null);

public sealed record EstimateApprovalContact(
    int Id,
    string FullName,
    string Position,
    bool IsPrimary);

public sealed record EstimateApprovalView(
    int Id,
    string Decision,
    string? ApprovedByName,
    string? ApprovedByRole,
    int? ContactId,
    string? ContactName,
    string RecordedByName,
    string? Remarks,
    DateTime? FollowUpDate,
    DateTime CreatedAt);

public sealed record EstimateApprovalContext(
    bool IsCompany,
    int? DefaultContactId,
    IReadOnlyList<EstimateApprovalContact> Contacts,
    EstimateApprovalView? LatestApproval,
    bool CanRecordDecision);

public sealed record EstimateVersionRow(
    int Id,
    int VersionNo,
    string EstimateNo,
    int Status,
    string StatusText,
    decimal TotalAmount,
    DateTime? SentAt,
    string? RevisionReason);

public sealed record EstimateStatusEventRow(
    int Status,
    string StatusText,
    string ChangedByName,
    DateTime CreatedAt,
    string? Remarks);

public sealed record EstimateContext(
    RepairOrderJobCard JobCard,
    Estimate? Estimate,
    IReadOnlyList<EstimateLineView> LaborLines,
    IReadOnlyList<EstimateLineView> PartLines,
    IReadOnlyList<EstimateVersionRow> Versions,
    decimal DiscountAmount,
    string? DiscountReason,
    bool CanEdit,
    EstimateApprovalContext Approval,
    IReadOnlyList<EstimateStatusEventRow> StatusHistory)
{
    public int NeedsPricingCount =>
        LaborLines.Count(line => line.NeedsPricing) + PartLines.Count(line => line.NeedsPricing);
}

public enum EstimateListTab
{
    All = 0,
    Draft = 1,
    Sent = 2,
    Approved = 3,
    PartiallyApproved = 4,
    Declined = 5,
    Superseded = 6
}

public sealed record EstimateListFilter(
    string? Search,
    EstimateListTab Tab,
    int Page,
    int PageSize,
    int? BranchId = null);

public sealed record EstimateQueueStats(
    int Drafts,
    int WaitingForManager,
    int WaitingForCustomer,
    int Answered);

public sealed record EstimateBranchOption(int Id, string Name, string BranchCode);

public sealed record EstimateListContext(
    string BranchName,
    string BranchCode,
    EstimateQueueStats Stats,
    IReadOnlyDictionary<EstimateListTab, int> TabCounts,
    int TotalCount,
    bool CanSelectBranch = false,
    IReadOnlyList<EstimateBranchOption>? Branches = null);

public sealed record EstimateQueueRow(
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    CustomerType CustomerType,
    string VehiclePlate,
    string VehicleMake,
    string VehicleModel,
    int VehicleModelYear,
    int RoStatus,
    string RoStatusText,
    string? EstimateNo,
    int? VersionNo,
    int? EstimateStatus,
    string EstimateStatusText,
    decimal? TotalAmount,
    DateTime? SentAt,
    DateTime UpdatedAt,
    DateTime? FollowUpDate,
    bool HasPendingDiscountApproval,
    bool IsSuperseded,
    string BranchName = "",
    string BranchCode = "");

public sealed record EstimateQueuePage(
    IReadOnlyList<EstimateQueueRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record EstimateLinePriceInput(int LineId, decimal? UnitPrice);

public sealed class EstimateLineInput
{
    public EstimateLineInput(
        int lineId,
        bool isLabor,
        string description,
        bool isCustomOrSpecial,
        decimal quantity,
        decimal? unitPrice,
        int status,
        bool isDeleted,
        int? serviceId = null,
        int? partId = null,
        decimal? catalogPrice = null)
    {
        LineId = lineId;
        IsLabor = isLabor;
        Description = description;
        IsCustomOrSpecial = isCustomOrSpecial;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Status = status;
        IsDeleted = isDeleted;
        ServiceId = serviceId;
        PartId = partId;
        CatalogPrice = catalogPrice;
    }

    public int LineId { get; set; }
    public bool IsLabor { get; set; }
    public string Description { get; set; }
    public bool IsCustomOrSpecial { get; set; }
    public decimal Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public int Status { get; set; }
    public bool IsDeleted { get; set; }
    public int? ServiceId { get; set; }
    public int? PartId { get; set; }
    public decimal? CatalogPrice { get; set; }
}

public sealed record EstimateLineDecisionInput(int LineId, int Status);

public sealed record EstimateVersionDiffRow(
    string ChangeType,
    string Target,
    string? From,
    string? To,
    decimal? DeltaAmount = null);

public sealed record EstimateVersionDiff(
    int FromVersion,
    string FromEstimateNo,
    int ToVersion,
    string ToEstimateNo,
    IReadOnlyList<EstimateVersionDiffRow> Rows);

public sealed record RecordEstimateDecisionRequest(
    int RepairOrderId,
    string Decision,
    IReadOnlyList<EstimateLineDecisionInput> LaborLineStatuses,
    IReadOnlyList<EstimateLineDecisionInput> PartLineStatuses,
    string? ApprovedByName,
    string? ApprovedByRole,
    int? ContactId,
    string? Remarks,
    DateTime? FollowUpDate = null);

public sealed record SaveEstimateRequest(
    int RepairOrderId,
    decimal DiscountAmount,
    IReadOnlyList<EstimateLinePriceInput> LaborPrices,
    IReadOnlyList<EstimateLinePriceInput> PartPrices,
    string? DiscountReason = null,
    IReadOnlyList<EstimateLineInput>? Lines = null,
    string? RevisionReason = null);

public sealed record SaveEstimateResult(
    Estimate Estimate,
    bool DiscountApprovalRequested,
    int NeedsPricingCount,
    string Message);

public interface IEstimateService
{
    Task<EstimateListContext> GetListContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default);

    Task<EstimateQueuePage> GetQueuePageAsync(
        EstimateListFilter filter,
        CancellationToken cancellationToken = default);

    Task<EstimateContext?> GetContextAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);

    Task<SaveEstimateResult> SaveDraftAsync(
        SaveEstimateRequest request,
        CancellationToken cancellationToken = default);

    Task<Estimate> SendAsync(
        SaveEstimateRequest request,
        CancellationToken cancellationToken = default);

    Task<Estimate> RecordDecisionAsync(
        RecordEstimateDecisionRequest request,
        CancellationToken cancellationToken = default);

    Task<EstimateContext> CreateRevisionAsync(
        int repairOrderId,
        string revisionReason,
        CancellationToken cancellationToken = default);

    Task<EstimateVersionDiff> GetVersionDiffAsync(
        int fromEstimateId,
        int toEstimateId,
        CancellationToken cancellationToken = default);

    Task DiscardDraftAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);
}

public sealed class EstimateService : IEstimateService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly IRepairOrderService _repairOrders;
    private readonly IStatusWorkflowService _statusWorkflow;
    private readonly ICurrentUser _currentUser;

    public EstimateService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        IRepairOrderService repairOrders,
        IStatusWorkflowService statusWorkflow,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _repairOrders = repairOrders;
        _statusWorkflow = statusWorkflow;
        _currentUser = currentUser;
    }

    public async Task<EstimateListContext> GetListContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default)
    {
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canSelectBranch
            ? (branchId is > 0 ? branchId : null)
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(item => !item.IsDeleted)
                .OrderBy(item => item.Name)
                .Select(item => new EstimateBranchOption(item.Id, item.Name, item.BranchCode))
                .ToListAsync(cancellationToken)
            : Array.Empty<EstimateBranchOption>().ToList();

        var selectedBranch = scopedBranchId is int id
            ? await dbContext.Branches
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == id, cancellationToken)
            : null;

        var snapshot = await LoadSnapshotAsync(dbContext, scopedBranchId, cancellationToken);

        return new EstimateListContext(
            selectedBranch?.Name ?? (canSelectBranch ? "All branches" : "—"),
            selectedBranch?.BranchCode ?? (canSelectBranch ? "ALL" : "—"),
            BuildStats(snapshot.Latest),
            BuildTabCounts(snapshot),
            snapshot.Latest.Count,
            canSelectBranch,
            branches);
    }

    public async Task<EstimateQueuePage> GetQueuePageAsync(
        EstimateListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canSelectBranch
            ? (filter.BranchId is > 0 ? filter.BranchId : null)
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var snapshot = await LoadSnapshotAsync(dbContext, scopedBranchId, cancellationToken);

        var source = filter.Tab == EstimateListTab.Superseded
            ? snapshot.Superseded
            : snapshot.Latest;

        IEnumerable<EstimateQueueRow> filtered = source;

        if (filter.Tab is not EstimateListTab.All and not EstimateListTab.Superseded)
        {
            filtered = filtered.Where(row => MatchesTab(row, filter.Tab));
        }

        var search = filter.Search?.Trim();
        if (!string.IsNullOrWhiteSpace(search))
        {
            filtered = filtered.Where(row => MatchesSearch(row, search));
        }

        var ordered = filtered
            .OrderByDescending(row => row.UpdatedAt)
            .ThenByDescending(row => row.VersionNo ?? 0)
            .ThenByDescending(row => row.RepairOrderId)
            .ToList();

        var totalCount = ordered.Count;

        var items = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new EstimateQueuePage(items, totalCount, page, pageSize);
    }

    private sealed record EstimateSnapshotRow(
        int Id,
        int RepairOrderId,
        int VersionNo,
        string EstimateNo,
        int Status,
        decimal TotalAmount,
        DateTime? SentAt,
        DateTime UpdatedAt,
        int RoStatus,
        string RoNumber,
        string CustomerName,
        CustomerType CustomerType,
        string VehiclePlate,
        string VehicleMake,
        string VehicleModel,
        int VehicleModelYear,
        string BranchName,
        string BranchCode);

    private sealed record EstimateSnapshot(
        IReadOnlyList<EstimateQueueRow> Latest,
        IReadOnlyList<EstimateQueueRow> Superseded);

    private static async Task<EstimateSnapshot> LoadSnapshotAsync(
        AppDbContext dbContext,
        int? branchId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Estimates
            .AsNoTracking()
            .Where(estimate => estimate.RepairOrder != null);

        if (branchId is int scopedBranchId)
        {
            query = query.Where(estimate => estimate.RepairOrder!.BranchId == scopedBranchId);
        }

        var estimates = await query
            .Select(estimate => new EstimateSnapshotRow(
                estimate.Id,
                estimate.RepairOrderId,
                estimate.VersionNo,
                estimate.EstimateNo,
                estimate.Status,
                estimate.TotalAmount,
                estimate.SentAt,
                estimate.UpdatedAt,
                estimate.RepairOrder!.Status,
                estimate.RepairOrder.RoNumber,
                estimate.RepairOrder.Customer != null
                    ? estimate.RepairOrder.Customer.Name
                    : "Unknown customer",
                estimate.RepairOrder.Customer != null
                    ? estimate.RepairOrder.Customer.CustomerType
                    : CustomerType.Individual,
                estimate.RepairOrder.Vehicle != null
                    ? estimate.RepairOrder.Vehicle.PlateNumber
                    : string.Empty,
                estimate.RepairOrder.Vehicle != null
                    ? estimate.RepairOrder.Vehicle.Make
                    : string.Empty,
                estimate.RepairOrder.Vehicle != null
                    ? estimate.RepairOrder.Vehicle.Model
                    : string.Empty,
                estimate.RepairOrder.Vehicle != null
                    ? estimate.RepairOrder.Vehicle.ModelYear
                    : 0,
                estimate.RepairOrder.Branch != null
                    ? estimate.RepairOrder.Branch.Name
                    : "—",
                estimate.RepairOrder.Branch != null
                    ? estimate.RepairOrder.Branch.BranchCode
                    : "—"))
            .ToListAsync(cancellationToken);

        var latestByOrder = estimates
            .GroupBy(row => row.RepairOrderId)
            .Select(group => group
                .OrderByDescending(row => row.VersionNo)
                .ThenByDescending(row => row.Id)
                .First())
            .ToList();

        var latestIds = latestByOrder.Select(row => row.Id).ToHashSet();
        var superseded = estimates.Where(row => !latestIds.Contains(row.Id)).ToList();

        var approvalsQuery = dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(approval =>
                approval.RequestType == ApprovalRequestTypes.EstimateDiscount &&
                approval.ReferenceType == ApprovalReferenceTypes.Estimate &&
                approval.Status == ApprovalRequestStatus.Pending);

        if (branchId is int approvalBranchId)
        {
            approvalsQuery = approvalsQuery.Where(approval => approval.BranchId == approvalBranchId);
        }

        var pendingApprovalIds = await approvalsQuery
            .Select(approval => approval.ReferenceId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var pendingSet = pendingApprovalIds.ToHashSet();

        var followUpDates = latestIds.Count == 0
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

        EstimateQueueRow ToRow(EstimateSnapshotRow row, bool isSuperseded) =>
            new(
                row.RepairOrderId,
                row.RoNumber,
                row.CustomerName,
                row.CustomerType,
                row.VehiclePlate,
                row.VehicleMake,
                row.VehicleModel,
                row.VehicleModelYear,
                row.RoStatus,
                row.RoStatus.ToDisplayText(),
                row.EstimateNo,
                row.VersionNo,
                row.Status,
                row.Status.ToEstimateStatusText(),
                row.TotalAmount,
                row.SentAt,
                row.UpdatedAt,
                followUpDates.GetValueOrDefault(row.Id),
                pendingSet.Contains(row.Id),
                isSuperseded,
                row.BranchName,
                row.BranchCode);

        return new EstimateSnapshot(
            latestByOrder.Select(row => ToRow(row, false)).ToList(),
            superseded.Select(row => ToRow(row, true)).ToList());
    }

    private static EstimateQueueStats BuildStats(IReadOnlyList<EstimateQueueRow> latest)
    {
        var drafts = latest.Count(row => row.EstimateStatus == (int)EstimateStatus.Draft);
        var waitingForManager = latest.Count(row => row.HasPendingDiscountApproval);
        var waitingForCustomer = latest.Count(row =>
            row.EstimateStatus is (int)EstimateStatus.Sent or (int)EstimateStatus.NeedsTime);
        var answered = latest.Count(row =>
            row.EstimateStatus is (int)EstimateStatus.Approved
                or (int)EstimateStatus.PartiallyApproved
                or (int)EstimateStatus.Declined);

        return new EstimateQueueStats(drafts, waitingForManager, waitingForCustomer, answered);
    }

    private static IReadOnlyDictionary<EstimateListTab, int> BuildTabCounts(EstimateSnapshot snapshot)
    {
        var latest = snapshot.Latest;

        return new Dictionary<EstimateListTab, int>
        {
            [EstimateListTab.All] = latest.Count,
            [EstimateListTab.Draft] = latest.Count(row => row.EstimateStatus == (int)EstimateStatus.Draft),
            [EstimateListTab.Sent] = latest.Count(row =>
                row.EstimateStatus is (int)EstimateStatus.Sent or (int)EstimateStatus.NeedsTime),
            [EstimateListTab.Approved] = latest.Count(row => row.EstimateStatus == (int)EstimateStatus.Approved),
            [EstimateListTab.PartiallyApproved] = latest.Count(row =>
                row.EstimateStatus == (int)EstimateStatus.PartiallyApproved),
            [EstimateListTab.Declined] = latest.Count(row => row.EstimateStatus == (int)EstimateStatus.Declined),
            [EstimateListTab.Superseded] = snapshot.Superseded.Count
        };
    }

    private static bool MatchesTab(EstimateQueueRow row, EstimateListTab tab) => tab switch
    {
        EstimateListTab.Draft => row.EstimateStatus == (int)EstimateStatus.Draft,
        EstimateListTab.Sent => row.EstimateStatus is (int)EstimateStatus.Sent or (int)EstimateStatus.NeedsTime,
        EstimateListTab.Approved => row.EstimateStatus == (int)EstimateStatus.Approved,
        EstimateListTab.PartiallyApproved => row.EstimateStatus == (int)EstimateStatus.PartiallyApproved,
        EstimateListTab.Declined => row.EstimateStatus == (int)EstimateStatus.Declined,
        _ => true
    };

    private static bool MatchesSearch(EstimateQueueRow row, string search)
    {
        static bool Has(string? value, string term) =>
            !string.IsNullOrWhiteSpace(value) &&
            value.Contains(term, StringComparison.OrdinalIgnoreCase);

        return Has(row.EstimateNo, search) ||
               Has(row.RoNumber, search) ||
               Has(row.CustomerName, search) ||
               Has(row.VehiclePlate, search) ||
               Has(row.VehicleMake, search) ||
               Has(row.VehicleModel, search);
    }

    public async Task<EstimateContext?> GetContextAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        var canViewAll = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var userBranchId = canViewAll
            ? _currentUser.BranchId
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var orderQuery = dbContext.RepairOrders
            .AsNoTracking()
            .Where(order => order.Id == repairOrderId);

        if (!canViewAll && userBranchId is int scopedBranchId)
        {
            orderQuery = orderQuery.Where(order => order.BranchId == scopedBranchId);
        }

        var orderInfo = await orderQuery
            .Select(order => new
            {
                order.Id,
                order.CustomerId,
                order.ContactId,
                CustomerType = order.Customer != null
                    ? order.Customer.CustomerType
                    : CustomerType.Individual,
                order.Status
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (orderInfo is null)
        {
            return null;
        }

        var jobCard = await _repairOrders.GetJobCardAsync(repairOrderId, cancellationToken);
        if (jobCard is null)
        {
            return null;
        }

        var estimates = await dbContext.Estimates
            .AsNoTracking()
            .Include(estimate => estimate.PreparedByUser)
            .Where(estimate => estimate.RepairOrderId == repairOrderId)
            .OrderByDescending(estimate => estimate.VersionNo)
            .ToListAsync(cancellationToken);

        var latest = estimates.FirstOrDefault();

        var versions = estimates.Select(estimate => new EstimateVersionRow(
            estimate.Id,
            estimate.VersionNo,
            estimate.EstimateNo,
            estimate.Status,
            estimate.Status.ToEstimateStatusText(),
            estimate.TotalAmount,
            estimate.SentAt,
            estimate.RevisionReason)).ToList();

        var approval = await LoadApprovalContextAsync(
            dbContext,
            orderInfo.CustomerId,
            orderInfo.ContactId,
            orderInfo.CustomerType,
            orderInfo.Status,
            latest,
            cancellationToken);

        var statusHistory = await dbContext.RepairOrderStatusHistory
            .AsNoTracking()
            .Include(history => history.ChangedByUser)
            .Where(history => history.RepairOrderId == repairOrderId)
            .OrderByDescending(history => history.CreatedAt)
            .ThenByDescending(history => history.Id)
            .ToListAsync(cancellationToken);

        var statusHistoryRows = statusHistory.Select(history => new EstimateStatusEventRow(
            history.ToStatus,
            history.ToStatus.ToDisplayText(),
            history.ChangedByUser?.FullName ?? "System",
            history.CreatedAt,
            history.Remarks)).ToList();

        if (latest is null)
        {
            return new EstimateContext(
                jobCard,
                null,
                Array.Empty<EstimateLineView>(),
                Array.Empty<EstimateLineView>(),
                versions,
                0m,
                null,
                false,
                approval,
                statusHistoryRows);
        }

        var laborLines = await dbContext.RepairOrderLabor
            .AsNoTracking()
            .Where(line => line.EstimateId == latest.Id && !line.IsDeleted)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Where(line => line.EstimateId == latest.Id && !line.IsDeleted)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var serviceIds = laborLines
            .Where(line => line.ServiceId is not null)
            .Select(line => line.ServiceId!.Value)
            .Distinct()
            .ToList();

        var serviceRates = serviceIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await dbContext.Services
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(service => serviceIds.Contains(service.Id))
                .ToDictionaryAsync(service => service.Id, service => service.LaborRate, cancellationToken);

        var partIds = partLines
            .Where(line => line.PartId is not null)
            .Select(line => line.PartId!.Value)
            .Distinct()
            .ToList();

        var partPrices = partIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await dbContext.Parts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(part => partIds.Contains(part.Id))
                .ToDictionaryAsync(part => part.Id, part => part.SellingPrice, cancellationToken);

        var laborViews = laborLines.Select(line =>
        {
            var isCustom = line.ServiceId is null;
            var catalogRate = !isCustom && serviceRates.TryGetValue(line.ServiceId!.Value, out var knownRate)
                ? knownRate
                : (decimal?)null;
            var rate = line.LaborRate ?? catalogRate;
            var total = rate is null ? (decimal?)null : Round(line.EstimatedHours * rate.Value);

            return new EstimateLineView(
                line.Id,
                true,
                line.Description,
                isCustom,
                line.EstimatedHours,
                rate,
                total,
                rate is null or <= 0,
                line.Status,
                line.ServiceId,
                null,
                catalogRate);
        }).ToList();

        var partViews = partLines.Select(line =>
        {
            var isSpecial = line.PartId is null;
            var catalogPrice = !isSpecial && partPrices.TryGetValue(line.PartId!.Value, out var knownPrice)
                ? knownPrice
                : (decimal?)null;
            var price = line.UnitPrice ?? catalogPrice;
            var total = price is null ? (decimal?)null : Round(line.Quantity * price.Value);

            return new EstimateLineView(
                line.Id,
                false,
                line.Description,
                isSpecial,
                line.Quantity,
                price,
                total,
                price is null or <= 0,
                line.Status,
                null,
                line.PartId,
                catalogPrice);
        }).ToList();

        return new EstimateContext(
            jobCard,
            latest,
            laborViews,
            partViews,
            versions,
            latest.DiscountAmount,
            latest.DiscountReason,
            latest.Status == (int)EstimateStatus.Draft && _currentUser.HasPermission(Permissions.EstimatesPrice),
            approval,
            statusHistoryRows);
    }

    public async Task<SaveEstimateResult> SaveDraftAsync(
        SaveEstimateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.EstimatesPrice);

        var userId = RequireUserId();
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await LoadRepairOrderAsync(dbContext, request.RepairOrderId, branchId, cancellationToken);
        var estimate = await LoadLatestEstimateAsync(dbContext, repairOrder.Id, cancellationToken)
            ?? throw new InvalidOperationException("Encode the job card before pricing this repair order.");

        if (estimate.Status != (int)EstimateStatus.Draft)
        {
            throw new InvalidOperationException(
                "This estimate has already been sent. Create a revision to price additional work.");
        }

        var result = await ApplyPricingAsync(
            dbContext,
            estimate,
            request,
            userId,
            branchId,
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return result;
    }

    public async Task<Estimate> SendAsync(
        SaveEstimateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.EstimatesSend);

        var userId = RequireUserId();
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await LoadRepairOrderAsync(dbContext, request.RepairOrderId, branchId, cancellationToken);
        var estimate = await LoadLatestEstimateAsync(dbContext, repairOrder.Id, cancellationToken)
            ?? throw new InvalidOperationException("Encode the job card before sending an estimate.");

        if (estimate.Status != (int)EstimateStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft estimate can be sent.");
        }

        if (estimate.VersionNo > 1 &&
            string.IsNullOrWhiteSpace(request.RevisionReason ?? estimate.RevisionReason))
        {
            throw new InvalidOperationException(
                "Enter the reason for the revision before sending the revised estimate.");
        }

        var result = await ApplyPricingAsync(
            dbContext,
            estimate,
            request,
            userId,
            branchId,
            cancellationToken);

        if (result.NeedsPricingCount > 0)
        {
            throw new InvalidOperationException(
                $"{result.NeedsPricingCount} line(s) still need pricing. Enter a price for every line before sending.");
        }

        if (estimate.VersionNo > 1)
        {
            var previous = await dbContext.Estimates
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    candidate =>
                        candidate.RepairOrderId == repairOrder.Id &&
                        candidate.VersionNo == estimate.VersionNo - 1,
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Version {estimate.VersionNo - 1} of this estimate could not be found.");

            if (!await HasRevisionDifferencesAsync(dbContext, previous, estimate, cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Make at least one change from Version {previous.VersionNo} before sending this revised estimate.");
            }
        }

        var subtotal = estimate.LaborSubtotal + estimate.PartsSubtotal;
        var discountThreshold = Round(subtotal * EstimatePolicy.DiscountApprovalPercent / 100m);

        if (estimate.DiscountAmount > discountThreshold)
        {
            var approvedByManager = await dbContext.ApprovalRequests
                .Include(request => request.DecidedByUser)
                    .ThenInclude(user => user!.Role)
                .AnyAsync(
                    request =>
                        request.ReferenceType == ApprovalReferenceTypes.Estimate &&
                        request.ReferenceId == estimate.Id &&
                        request.RequestType == ApprovalRequestTypes.EstimateDiscount &&
                        request.Status == ApprovalRequestStatus.Approved &&
                        request.Amount >= estimate.DiscountAmount &&
                        request.DecidedByUser != null &&
                        request.DecidedByUser.Role != null &&
                        request.DecidedByUser.Role.Name == RoleNames.BranchManager,
                    cancellationToken);

            if (!approvedByManager)
            {
                throw new InvalidOperationException(
                    $"A discount above {EstimatePolicy.DiscountApprovalPercent:0.##}% of the subtotal needs " +
                    "Branch Manager approval before this estimate can be sent.");
            }
        }

        var now = DateTime.UtcNow;
        estimate.Status = (int)EstimateStatus.Sent;
        estimate.SentAt = now;
        estimate.UpdatedAt = now;

        var previousEstimates = await dbContext.Estimates
            .Where(candidate =>
                candidate.RepairOrderId == repairOrder.Id &&
                candidate.Id != estimate.Id &&
                candidate.Status != (int)EstimateStatus.Superseded)
            .ToListAsync(cancellationToken);

        foreach (var previous in previousEstimates)
        {
            var oldStatus = previous.Status;
            previous.Status = (int)EstimateStatus.Superseded;
            previous.UpdatedAt = now;

            dbContext.AuditLogs.Add(new AuditLog
            {
                BranchId = branchId,
                UserId = userId,
                Action = "Superseded",
                TableName = "Estimates",
                RecordId = previous.Id,
                RecordLabel = previous.EstimateNo,
                Description = $"Estimate {previous.EstimateNo} v{previous.VersionNo} was superseded by {estimate.EstimateNo} v{estimate.VersionNo}.",
                OldValues = $"{{\"Status\":{oldStatus},\"SupersededBy\":{estimate.Id}}}",
                NewValues = $"{{\"Status\":{(int)EstimateStatus.Superseded}}}",
                CreatedAt = now
            });
        }

        if (estimate.VersionNo == 1 &&
            (RepairOrderStatus)repairOrder.Status == RepairOrderStatus.AwaitingEstimate)
        {
            await _statusWorkflow.ChangeStatusAsync(
                dbContext,
                new ChangeRepairOrderStatusRequest(
                    repairOrder.Id,
                    RepairOrderStatus.EstimateSent,
                    $"Estimate {estimate.EstimateNo} version {estimate.VersionNo} sent to the customer."),
                cancellationToken);
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Sent",
            TableName = "Estimates",
            RecordId = estimate.Id,
            RecordLabel = estimate.EstimateNo,
            Description = estimate.VersionNo > 1
                ? $"Revised estimate (Version {estimate.VersionNo}) sent"
                : $"Estimate {estimate.EstimateNo} v{estimate.VersionNo} sent to the customer.",
            NewValues = $"{{\"Status\":{(int)EstimateStatus.Sent},\"TotalAmount\":{estimate.TotalAmount}}}",
            CreatedAt = now
        });

        if (estimate.VersionNo > 1)
        {
            dbContext.RepairOrderStatusHistory.Add(new RepairOrderStatusHistory
            {
                RepairOrderId = repairOrder.Id,
                FromStatus = null,
                ToStatus = repairOrder.Status,
                ChangedBy = userId,
                Remarks = $"Revised estimate (Version {estimate.VersionNo}) sent",
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return estimate;
    }

    public async Task<Estimate> RecordDecisionAsync(
        RecordEstimateDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.EstimatesApprove);

        var userId = RequireUserId();
        var branchId = RequireBranchId();
        var decision = NormalizeDecision(request.Decision);

        var remarks = request.Remarks?.Trim();
        if (remarks?.Length > 255)
        {
            throw new InvalidOperationException("Remarks must be 255 characters or fewer.");
        }

        if (decision == EstimateDecision.Declined && string.IsNullOrWhiteSpace(remarks))
        {
            throw new InvalidOperationException("Enter a reason for declining the estimate.");
        }

        var followUpDate = request.FollowUpDate?.Date;
        if (decision == EstimateDecision.NeedsTime && followUpDate is null)
        {
            throw new InvalidOperationException("Enter a follow-up date for the customer's answer.");
        }

        if (followUpDate is not null && followUpDate < DateTime.UtcNow.Date)
        {
            throw new InvalidOperationException("The follow-up date cannot be in the past.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await LoadRepairOrderAsync(dbContext, request.RepairOrderId, branchId, cancellationToken);

        if (repairOrder.Status != (int)RepairOrderStatus.EstimateSent &&
            repairOrder.Status != (int)RepairOrderStatus.OnHold)
        {
            throw new InvalidOperationException(
                "The repair order is not awaiting the customer's estimate decision.");
        }

        var customer = await dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == repairOrder.CustomerId, cancellationToken)
            ?? throw new InvalidOperationException("The repair order customer could not be found.");

        var estimate = await LoadLatestEstimateAsync(dbContext, repairOrder.Id, cancellationToken)
            ?? throw new InvalidOperationException("There is no estimate to record a decision for.");

        if (estimate.Status != (int)EstimateStatus.Sent &&
            estimate.Status != (int)EstimateStatus.NeedsTime)
        {
            throw new InvalidOperationException(
                "Only a sent estimate or an estimate waiting for the customer's answer can be decided.");
        }

        var laborLines = await dbContext.RepairOrderLabor
            .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var isCompany = customer.CustomerType == CustomerType.Company;
        var approvedByName = NormalizeApproverText(request.ApprovedByName, "Approver name", 70);
        var approvedByRole = NormalizeApproverText(request.ApprovedByRole, "Approver role", 50);
        int? contactId = null;

        if (isCompany)
        {
            if (approvedByName is null)
            {
                throw new InvalidOperationException(
                    "Enter the name of the company representative who approved the estimate.");
            }

            if (approvedByRole is null)
            {
                throw new InvalidOperationException(
                    "Enter the role of the company representative who approved the estimate.");
            }

            if (request.ContactId is null or <= 0)
            {
                throw new InvalidOperationException(
                    "Select the company contact who approved the estimate.");
            }

            var contactIsEligible = await dbContext.CustomerContacts
                .AsNoTracking()
                .AnyAsync(contact =>
                        contact.Id == request.ContactId &&
                        contact.CustomerId == customer.Id &&
                        contact.CanApproveRepairs &&
                        !contact.IsDeleted,
                    cancellationToken);

            if (!contactIsEligible)
            {
                throw new InvalidOperationException(
                    "Select a contact listed under this company who is allowed to approve repairs.");
            }

            contactId = request.ContactId;
        }

        ApplyDecisionToLines(decision, laborLines, partLines, request, now);

        estimate.Status = (int)DecisionToEstimateStatus(decision);
        estimate.UpdatedAt = now;

        dbContext.EstimateApprovals.Add(new EstimateApproval
        {
            EstimateId = estimate.Id,
            Decision = decision,
            ApprovedByName = approvedByName,
            ApprovedByRole = approvedByRole,
            ContactId = contactId,
            RecordedBy = userId,
            Remarks = remarks,
            FollowUpDate = decision == EstimateDecision.NeedsTime ? followUpDate : null,
            CreatedAt = now
        });

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "CustomerDecisionRecorded",
            TableName = "Estimates",
            RecordId = estimate.Id,
            RecordLabel = estimate.EstimateNo,
            Description = $"Customer decision recorded: {decision}.",
            NewValues = $"{{\"Status\":{estimate.Status},\"Decision\":\"{decision}\"}}",
            CreatedAt = now
        });

        var roStatus = decision switch
        {
            EstimateDecision.Approved => RepairOrderStatus.Approved,
            EstimateDecision.PartiallyApproved => RepairOrderStatus.Approved,
            EstimateDecision.Declined => RepairOrderStatus.Declined,
            EstimateDecision.NeedsTime => RepairOrderStatus.OnHold,
            _ => throw new InvalidOperationException("Unsupported customer decision.")
        };

        await _statusWorkflow.ChangeStatusAsync(
            dbContext,
            new ChangeRepairOrderStatusRequest(
                repairOrder.Id,
                roStatus,
                BuildRepairOrderRemarks(decision, estimate.EstimateNo, remarks, followUpDate)),
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return estimate;
    }

    public async Task<EstimateContext> CreateRevisionAsync(
        int repairOrderId,
        string revisionReason,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.EstimatesDraft);

        var reason = revisionReason?.Trim() ?? string.Empty;
        if (reason.Length == 0)
        {
            throw new InvalidOperationException("Enter the additional work or reason for the revision.");
        }

        if (reason.Length > 255)
        {
            throw new InvalidOperationException("The revision reason must be 255 characters or fewer.");
        }

        var userId = RequireUserId();
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await LoadRepairOrderAsync(dbContext, repairOrderId, branchId, cancellationToken);

        if ((RepairOrderStatus)repairOrder.Status != RepairOrderStatus.EstimateSent)
        {
            throw new InvalidOperationException(
                "A revision can only be created when the repair order is Estimate Sent.");
        }

        var current = await LoadLatestEstimateAsync(dbContext, repairOrder.Id, cancellationToken)
            ?? throw new InvalidOperationException("There is no estimate to revise.");

        var hasOpenDraft = await dbContext.Estimates
            .AnyAsync(
                estimate =>
                    estimate.RepairOrderId == repairOrder.Id &&
                    estimate.Status == (int)EstimateStatus.Draft,
                cancellationToken);

        if (hasOpenDraft)
        {
            throw new InvalidOperationException(
                "Send or discard the open draft revision before creating another revision.");
        }

        if (current.Status != (int)EstimateStatus.Sent)
        {
            throw new InvalidOperationException("Only the latest sent estimate can be revised.");
        }

        var now = DateTime.UtcNow;

        var laborLines = await dbContext.RepairOrderLabor
            .Where(line => line.EstimateId == current.Id && !line.IsDeleted)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .Where(line => line.EstimateId == current.Id && !line.IsDeleted)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var laborSubtotal = Round(laborLines.Sum(line => line.LineTotal ?? 0m));
        var partsSubtotal = Round(partLines.Sum(line => line.LineTotal ?? 0m));
        var taxable = laborSubtotal + partsSubtotal;
        var vatAmount = Round(taxable * EstimatePolicy.VatRate / 100m);

        var revision = new Estimate
        {
            EstimateNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Estimate, branchId, cancellationToken),
            RepairOrderId = repairOrder.Id,
            VersionNo = current.VersionNo + 1,
            PreparedBy = userId,
            Status = (int)EstimateStatus.Draft,
            PartsSubtotal = partsSubtotal,
            LaborSubtotal = laborSubtotal,
            DiscountAmount = 0m,
            VatRate = EstimatePolicy.VatRate,
            VatAmount = vatAmount,
            TotalAmount = taxable + vatAmount,
            RevisionReason = reason,
            Notes = current.Notes,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.Estimates.Add(revision);

        foreach (var line in laborLines)
        {
            dbContext.RepairOrderLabor.Add(new RepairOrderLabor
            {
                RepairOrderId = repairOrder.Id,
                Estimate = revision,
                ServiceId = line.ServiceId,
                Description = line.Description,
                IsCustom = line.IsCustom,
                TechnicianId = line.TechnicianId,
                EstimatedHours = line.EstimatedHours,
                ActualHours = line.ActualHours,
                LaborRate = line.LaborRate,
                LineTotal = line.LineTotal,
                PerformedDate = line.PerformedDate,
                Status = (int)RepairOrderLineStatus.Pending,
                EncodedBy = userId,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        foreach (var line in partLines)
        {
            dbContext.RepairOrderParts.Add(new RepairOrderPart
            {
                RepairOrderId = repairOrder.Id,
                Estimate = revision,
                PartId = line.PartId,
                Description = line.Description,
                IsSpecialOrder = line.IsSpecialOrder,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                LineTotal = line.LineTotal,
                Status = (int)RepairOrderLineStatus.Pending,
                EncodedBy = userId,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Revised",
            TableName = "Estimates",
            RecordId = revision.Id,
            RecordLabel = revision.EstimateNo,
            Description = $"Estimate revised to v{revision.VersionNo}: {reason}",
            OldValues = $"{{\"EstimateId\":{current.Id},\"VersionNo\":{current.VersionNo}}}",
            NewValues = $"{{\"VersionNo\":{revision.VersionNo}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetContextAsync(repairOrderId, cancellationToken)
            ?? throw new InvalidOperationException("The revised estimate could not be loaded.");
    }

    public async Task DiscardDraftAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.EstimatesDraft);

        var userId = RequireUserId();
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await LoadRepairOrderAsync(dbContext, repairOrderId, branchId, cancellationToken);
        var estimate = await LoadLatestEstimateAsync(dbContext, repairOrder.Id, cancellationToken)
            ?? throw new InvalidOperationException("There is no draft estimate to discard.");

        if (estimate.Status != (int)EstimateStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft estimate can be discarded.");
        }

        var previous = await dbContext.Estimates
            .Where(candidate =>
                candidate.RepairOrderId == repairOrder.Id &&
                candidate.VersionNo < estimate.VersionNo)
            .OrderByDescending(candidate => candidate.VersionNo)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "This is the first estimate, so there is no sent version to fall back to.");

        var now = DateTime.UtcNow;

        var laborLines = await dbContext.RepairOrderLabor
            .Where(line => line.EstimateId == estimate.Id)
            .ToListAsync(cancellationToken);
        var partLines = await dbContext.RepairOrderParts
            .Where(line => line.EstimateId == estimate.Id)
            .ToListAsync(cancellationToken);

        var approvals = await dbContext.ApprovalRequests
            .Where(approval =>
                approval.ReferenceType == ApprovalReferenceTypes.Estimate &&
                approval.ReferenceId == estimate.Id)
            .ToListAsync(cancellationToken);

        dbContext.ApprovalRequests.RemoveRange(approvals);
        dbContext.RepairOrderLabor.RemoveRange(laborLines);
        dbContext.RepairOrderParts.RemoveRange(partLines);
        dbContext.Estimates.Remove(estimate);

        if ((RepairOrderStatus)repairOrder.Status == RepairOrderStatus.AwaitingEstimate)
        {
            await _statusWorkflow.ChangeStatusAsync(
                dbContext,
                new ChangeRepairOrderStatusRequest(
                    repairOrder.Id,
                    RepairOrderStatus.EstimateSent,
                    $"Draft revision {estimate.EstimateNo} was discarded; version {previous.VersionNo} remains active."),
                cancellationToken);
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "DiscardedDraft",
            TableName = "Estimates",
            RecordId = estimate.Id,
            RecordLabel = estimate.EstimateNo,
            Description = $"Draft revision {estimate.EstimateNo} v{estimate.VersionNo} was discarded.",
            OldValues = $"{{\"EstimateId\":{estimate.Id},\"VersionNo\":{estimate.VersionNo}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<EstimateVersionDiff> GetVersionDiffAsync(
        int fromEstimateId,
        int toEstimateId,
        CancellationToken cancellationToken = default)
    {
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var estimates = await dbContext.Estimates
            .AsNoTracking()
            .Where(estimate =>
                (estimate.Id == fromEstimateId || estimate.Id == toEstimateId) &&
                estimate.RepairOrder!.BranchId == branchId)
            .ToListAsync(cancellationToken);

        var fromEstimate = estimates.FirstOrDefault(estimate => estimate.Id == fromEstimateId)
            ?? throw new InvalidOperationException("The earlier estimate was not found in your branch.");
        var toEstimate = estimates.FirstOrDefault(estimate => estimate.Id == toEstimateId)
            ?? throw new InvalidOperationException("The later estimate was not found in your branch.");

        var estimateIds = new[] { fromEstimate.Id, toEstimate.Id };

        var laborLines = await dbContext.RepairOrderLabor
            .AsNoTracking()
            .Where(line => estimateIds.Contains(line.EstimateId) && !line.IsDeleted)
            .ToListAsync(cancellationToken);
        var partLines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Where(line => estimateIds.Contains(line.EstimateId) && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        static string Amount(decimal? value) =>
            value is null ? "—" : value.Value.ToString("N2", CultureInfo.InvariantCulture);

        var fromLines = new Dictionary<string, (bool IsLabor, string Description, decimal Quantity, decimal? Price, int Status)>();
        var toLines = new Dictionary<string, (bool IsLabor, string Description, decimal Quantity, decimal? Price, int Status)>();

        foreach (var line in laborLines.Where(line => line.EstimateId == fromEstimate.Id))
        {
            fromLines[VersionLineKey(true, line.ServiceId, line.Description)] =
                (true, line.Description, line.EstimatedHours, line.LaborRate, line.Status);
        }

        foreach (var line in partLines.Where(line => line.EstimateId == fromEstimate.Id))
        {
            fromLines[VersionLineKey(false, line.PartId, line.Description)] =
                (false, line.Description, line.Quantity, line.UnitPrice, line.Status);
        }

        foreach (var line in laborLines.Where(line => line.EstimateId == toEstimate.Id))
        {
            toLines[VersionLineKey(true, line.ServiceId, line.Description)] =
                (true, line.Description, line.EstimatedHours, line.LaborRate, line.Status);
        }

        foreach (var line in partLines.Where(line => line.EstimateId == toEstimate.Id))
        {
            toLines[VersionLineKey(false, line.PartId, line.Description)] =
                (false, line.Description, line.Quantity, line.UnitPrice, line.Status);
        }

        var rows = new List<EstimateVersionDiffRow>();

        foreach (var (key, line) in fromLines.Where(entry => !toLines.ContainsKey(entry.Key)))
        {
            rows.Add(new EstimateVersionDiffRow(
                "Removed",
                line.IsLabor ? "Labor" : "Part",
                $"{line.Description} · {Amount(line.Quantity)} × {Amount(line.Price)}",
                null,
                LineAmount(line.Quantity, line.Price) is { } amount ? -amount : null));
        }

        foreach (var (key, line) in toLines.Where(entry => !fromLines.ContainsKey(entry.Key)))
        {
            rows.Add(new EstimateVersionDiffRow(
                "Added",
                line.IsLabor ? "Labor" : "Part",
                null,
                $"{line.Description} · {Amount(line.Quantity)} × {Amount(line.Price)}",
                LineAmount(line.Quantity, line.Price)));
        }

        foreach (var (key, toLine) in toLines.Where(entry => fromLines.ContainsKey(entry.Key)))
        {
            var fromLine = fromLines[key];
            var label = toLine.Description;
            var delta = LineAmount(toLine.Quantity, toLine.Price) - LineAmount(fromLine.Quantity, fromLine.Price);
            var lineRows = new List<EstimateVersionDiffRow>();

            if (!string.Equals(fromLine.Description, toLine.Description, StringComparison.Ordinal))
            {
                lineRows.Add(new EstimateVersionDiffRow(
                    "Description changed",
                    label,
                    fromLine.Description,
                    toLine.Description));
            }

            if (fromLine.Quantity != toLine.Quantity)
            {
                lineRows.Add(new EstimateVersionDiffRow(
                    "Quantity changed",
                    label,
                    Amount(fromLine.Quantity),
                    Amount(toLine.Quantity)));
            }

            if (fromLine.Price != toLine.Price)
            {
                lineRows.Add(new EstimateVersionDiffRow(
                    "Price changed",
                    label,
                    Amount(fromLine.Price),
                    Amount(toLine.Price)));
            }

            if (fromLine.Status != toLine.Status)
            {
                lineRows.Add(new EstimateVersionDiffRow(
                    "Status changed",
                    label,
                    ((RepairOrderLineStatus)fromLine.Status).ToString(),
                    ((RepairOrderLineStatus)toLine.Status).ToString()));
            }

            if (lineRows.Count > 0)
            {
                lineRows[^1] = lineRows[^1] with { DeltaAmount = delta };
                rows.AddRange(lineRows);
            }
        }

        AddTotalDiff(rows, "Labor subtotal", fromEstimate.LaborSubtotal, toEstimate.LaborSubtotal, Amount);
        AddTotalDiff(rows, "Parts subtotal", fromEstimate.PartsSubtotal, toEstimate.PartsSubtotal, Amount);
        AddTotalDiff(rows, "Discount", fromEstimate.DiscountAmount, toEstimate.DiscountAmount, Amount);
        AddTotalDiff(rows, "VAT", fromEstimate.VatAmount, toEstimate.VatAmount, Amount);
        AddTotalDiff(rows, "Total", fromEstimate.TotalAmount, toEstimate.TotalAmount, Amount);

        return new EstimateVersionDiff(
            fromEstimate.VersionNo,
            fromEstimate.EstimateNo,
            toEstimate.VersionNo,
            toEstimate.EstimateNo,
            rows);
    }

    private static decimal? LineAmount(decimal quantity, decimal? price) =>
        price is null ? null : Round(quantity * price.Value);

    private static string VersionLineKey(bool isLabor, int? referenceId, string description) =>
        referenceId is not null
            ? $"{(isLabor ? "L" : "P")}:{referenceId.Value}"
            : $"{(isLabor ? "L" : "P")}:C:{description.Trim().ToLowerInvariant()}";

    private static async Task<bool> HasRevisionDifferencesAsync(
        AppDbContext dbContext,
        Estimate previous,
        Estimate current,
        CancellationToken cancellationToken)
    {
        var estimateIds = new[] { previous.Id, current.Id };

        var laborLines = await dbContext.RepairOrderLabor
            .AsNoTracking()
            .Where(line => estimateIds.Contains(line.EstimateId) && !line.IsDeleted)
            .ToListAsync(cancellationToken);
        var partLines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Where(line => estimateIds.Contains(line.EstimateId) && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        var previousLines = new Dictionary<string, (string Description, decimal Quantity, decimal? Price)>();
        var currentLines = new Dictionary<string, (string Description, decimal Quantity, decimal? Price)>();

        foreach (var line in laborLines.Where(line => line.EstimateId == previous.Id))
        {
            previousLines[VersionLineKey(true, line.ServiceId, line.Description)] =
                (line.Description, line.EstimatedHours, line.LaborRate);
        }

        foreach (var line in partLines.Where(line => line.EstimateId == previous.Id))
        {
            previousLines[VersionLineKey(false, line.PartId, line.Description)] =
                (line.Description, line.Quantity, line.UnitPrice);
        }

        foreach (var line in laborLines.Where(line => line.EstimateId == current.Id))
        {
            currentLines[VersionLineKey(true, line.ServiceId, line.Description)] =
                (line.Description, line.EstimatedHours, line.LaborRate);
        }

        foreach (var line in partLines.Where(line => line.EstimateId == current.Id))
        {
            currentLines[VersionLineKey(false, line.PartId, line.Description)] =
                (line.Description, line.Quantity, line.UnitPrice);
        }

        if (previousLines.Count != currentLines.Count)
        {
            return true;
        }

        foreach (var (key, previousLine) in previousLines)
        {
            if (!currentLines.TryGetValue(key, out var currentLine))
            {
                return true;
            }

            if (!string.Equals(previousLine.Description, currentLine.Description, StringComparison.Ordinal) ||
                previousLine.Quantity != currentLine.Quantity ||
                previousLine.Price != currentLine.Price)
            {
                return true;
            }
        }

        return previous.DiscountAmount != current.DiscountAmount;
    }

    private static void AddTotalDiff(
        List<EstimateVersionDiffRow> rows,
        string target,
        decimal from,
        decimal to,
        Func<decimal?, string> format)
    {
        if (from != to)
        {
            rows.Add(new EstimateVersionDiffRow("Total changed", target, format(from), format(to)));
        }
    }

    private static async Task<EstimateApprovalContext> LoadApprovalContextAsync(
        AppDbContext dbContext,
        int customerId,
        int? defaultContactId,
        CustomerType customerType,
        int repairOrderStatus,
        Estimate? latest,
        CancellationToken cancellationToken)
    {
        var isCompany = customerType == CustomerType.Company;
        IReadOnlyList<EstimateApprovalContact> contacts = Array.Empty<EstimateApprovalContact>();

        if (isCompany)
        {
            var contactEntities = await dbContext.CustomerContacts
                .AsNoTracking()
                .Where(contact =>
                    contact.CustomerId == customerId &&
                    contact.CanApproveRepairs &&
                    !contact.IsDeleted)
                .OrderByDescending(contact => contact.IsPrimary)
                .ThenBy(contact => contact.FullName)
                .ToListAsync(cancellationToken);

            contacts = contactEntities
                .Select(contact => new EstimateApprovalContact(
                    contact.Id,
                    contact.FullName,
                    contact.Position,
                    contact.IsPrimary))
                .ToList();
        }

        EstimateApprovalView? latestApproval = null;

        if (latest is not null)
        {
            var approval = await dbContext.EstimateApprovals
                .AsNoTracking()
                .Include(entity => entity.Contact)
                .Include(entity => entity.RecordedByUser)
                .Where(entity => entity.EstimateId == latest.Id)
                .OrderByDescending(entity => entity.CreatedAt)
                .ThenByDescending(entity => entity.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (approval is not null)
            {
                latestApproval = new EstimateApprovalView(
                    approval.Id,
                    approval.Decision,
                    approval.ApprovedByName,
                    approval.ApprovedByRole,
                    approval.ContactId,
                    approval.Contact?.FullName,
                    approval.RecordedByUser?.FullName ?? "—",
                    approval.Remarks,
                    approval.FollowUpDate,
                    approval.CreatedAt);
            }
        }

        var canRecord = latest is not null &&
                        (repairOrderStatus == (int)RepairOrderStatus.EstimateSent ||
                         repairOrderStatus == (int)RepairOrderStatus.OnHold) &&
                        (latest.Status == (int)EstimateStatus.Sent ||
                         latest.Status == (int)EstimateStatus.NeedsTime);

        return new EstimateApprovalContext(
            isCompany,
            defaultContactId,
            contacts,
            latestApproval,
            canRecord);
    }

    private static string NormalizeDecision(string? value)
    {
        var decision = new[]
        {
            EstimateDecision.Approved,
            EstimateDecision.PartiallyApproved,
            EstimateDecision.Declined,
            EstimateDecision.NeedsTime
        }.FirstOrDefault(candidate =>
            string.Equals(candidate, value?.Trim(), StringComparison.OrdinalIgnoreCase));

        return decision
            ?? throw new InvalidOperationException(
                "Select the customer's answer: Approved, Partially Approved, Declined, or Needs Time.");
    }

    private static string? NormalizeApproverText(string? value, string fieldName, int maxLength)
    {
        var text = value?.Trim();

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (text.Length > maxLength)
        {
            throw new InvalidOperationException(
                $"{fieldName} must be {maxLength} characters or fewer.");
        }

        return text;
    }

    private static void ApplyDecisionToLines(
        string decision,
        IReadOnlyList<RepairOrderLabor> laborLines,
        IReadOnlyList<RepairOrderPart> partLines,
        RecordEstimateDecisionRequest request,
        DateTime now)
    {
        var approved = (int)RepairOrderLineStatus.Approved;
        var declined = (int)RepairOrderLineStatus.Declined;

        if (decision == EstimateDecision.Approved)
        {
            SetAllLineStatuses(laborLines, partLines, approved, now);
            return;
        }

        if (decision == EstimateDecision.Declined)
        {
            SetAllLineStatuses(laborLines, partLines, declined, now);
            return;
        }

        if (decision == EstimateDecision.NeedsTime)
        {
            SetAllLineStatuses(
                laborLines,
                partLines,
                (int)RepairOrderLineStatus.Pending,
                now);
            return;
        }

        var laborInputs = BuildLineDecisionMap(
            request.LaborLineStatuses,
            laborLines.Select(line => line.Id),
            "labor");
        var partInputs = BuildLineDecisionMap(
            request.PartLineStatuses,
            partLines.Select(line => line.Id),
            "part");

        if (laborLines.Any(line => !laborInputs.ContainsKey(line.Id)) ||
            partLines.Any(line => !partInputs.ContainsKey(line.Id)))
        {
            throw new InvalidOperationException(
                "For a partial approval, mark every line as Approved or Declined.");
        }

        foreach (var line in laborLines)
        {
            ValidateLineDecision(laborInputs[line.Id]);
            line.Status = laborInputs[line.Id];
            line.UpdatedAt = now;
        }

        foreach (var line in partLines)
        {
            ValidateLineDecision(partInputs[line.Id]);
            line.Status = partInputs[line.Id];
            line.UpdatedAt = now;
        }

        var statuses = laborLines
            .Select(line => line.Status)
            .Concat(partLines.Select(line => line.Status))
            .ToList();

        if (!statuses.Contains(approved))
        {
            throw new InvalidOperationException(
                "A partial approval needs at least one approved line.");
        }
    }

    private static void SetAllLineStatuses(
        IReadOnlyList<RepairOrderLabor> laborLines,
        IReadOnlyList<RepairOrderPart> partLines,
        int status,
        DateTime now)
    {
        foreach (var line in laborLines)
        {
            line.Status = status;
            line.UpdatedAt = now;
        }

        foreach (var line in partLines)
        {
            line.Status = status;
            line.UpdatedAt = now;
        }
    }

    private static void ValidateLineDecision(int status)
    {
        if (status != (int)RepairOrderLineStatus.Approved &&
            status != (int)RepairOrderLineStatus.Declined)
        {
            throw new InvalidOperationException(
                "Each line must be marked Approved or Declined for a partial approval.");
        }
    }

    private static IReadOnlyDictionary<int, int> BuildLineDecisionMap(
        IReadOnlyList<EstimateLineDecisionInput>? inputs,
        IEnumerable<int> expectedLineIds,
        string lineType)
    {
        var submitted = inputs ?? Array.Empty<EstimateLineDecisionInput>();
        var duplicateLineId = submitted
            .GroupBy(input => input.LineId)
            .FirstOrDefault(group => group.Count() > 1)?.Key;

        if (duplicateLineId is not null)
        {
            throw new InvalidOperationException(
                $"The {lineType} line {duplicateLineId} has more than one customer answer.");
        }

        var expected = expectedLineIds.ToHashSet();
        var unknownLineId = submitted
            .Select(input => (int?)input.LineId)
            .FirstOrDefault(lineId => lineId is null || !expected.Contains(lineId.Value));

        if (unknownLineId is not null)
        {
            throw new InvalidOperationException(
                $"The selected {lineType} line does not belong to this estimate.");
        }

        var result = submitted.ToDictionary(input => input.LineId, input => input.Status);

        if (expected.Any(lineId => !result.ContainsKey(lineId)))
        {
            throw new InvalidOperationException(
                "For a partial approval, mark every line as Approved or Declined.");
        }

        foreach (var status in result.Values)
        {
            ValidateLineDecision(status);
        }

        return result;
    }

    private static EstimateStatus DecisionToEstimateStatus(string decision) => decision switch
    {
        EstimateDecision.Approved => EstimateStatus.Approved,
        EstimateDecision.PartiallyApproved => EstimateStatus.PartiallyApproved,
        EstimateDecision.Declined => EstimateStatus.Declined,
        EstimateDecision.NeedsTime => EstimateStatus.NeedsTime,
        _ => throw new InvalidOperationException("Unsupported customer decision.")
    };

    private static string BuildRepairOrderRemarks(
        string decision,
        string estimateNo,
        string? remarks,
        DateTime? followUpDate)
    {
        var prefix = decision == EstimateDecision.NeedsTime && followUpDate is not null
            ? $"Customer needs time; follow-up on {followUpDate:yyyy-MM-dd}."
            : $"Customer decision: {decision} for estimate {estimateNo}.";

        var text = string.IsNullOrWhiteSpace(remarks)
            ? prefix
            : $"{prefix} {remarks!.Trim()}";

        return text.Length <= 255 ? text : text[..255];
    }

    private static async Task ApplyLineChangesAsync(
        AppDbContext dbContext,
        Estimate estimate,
        IReadOnlyList<EstimateLineInput>? lines,
        int userId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (lines is null || lines.Count == 0)
        {
            return;
        }

        var laborInputs = lines.Where(line => line.IsLabor).ToList();
        var partInputs = lines.Where(line => !line.IsLabor).ToList();

        var laborEntities = await dbContext.RepairOrderLabor
            .Where(line => line.EstimateId == estimate.Id)
            .ToListAsync(cancellationToken);
        var partEntities = await dbContext.RepairOrderParts
            .Where(line => line.EstimateId == estimate.Id)
            .ToListAsync(cancellationToken);

        foreach (var line in laborEntities)
        {
            var input = laborInputs.FirstOrDefault(candidate => candidate.LineId == line.Id);
            if (input is null || input.IsDeleted)
            {
                line.IsDeleted = true;
                line.UpdatedAt = now;
            }
        }

        foreach (var line in partEntities)
        {
            var input = partInputs.FirstOrDefault(candidate => candidate.LineId == line.Id);
            if (input is null || input.IsDeleted)
            {
                line.IsDeleted = true;
                line.UpdatedAt = now;
            }
        }

        foreach (var input in laborInputs.Where(input => !input.IsDeleted))
        {
            ValidateLineInput(input);
            var line = input.LineId > 0
                ? laborEntities.FirstOrDefault(candidate => candidate.Id == input.LineId)
                    ?? throw new InvalidOperationException("One labor line no longer belongs to this estimate.")
                : new RepairOrderLabor
                {
                    RepairOrderId = estimate.RepairOrderId,
                    EstimateId = estimate.Id,
                    CreatedAt = now,
                    EncodedBy = userId
                };

            var serviceId = input.IsCustomOrSpecial
                ? null
                : input.ServiceId ?? line.ServiceId;
            line.ServiceId = serviceId;
            line.IsCustom = serviceId is null;
            line.Description = input.Description.Trim();
            line.EstimatedHours = input.Quantity;
            line.LaborRate = input.UnitPrice;
            line.LineTotal = null;
            line.IsDeleted = false;
            line.EncodedBy = userId;
            line.UpdatedAt = now;

            if (input.LineId <= 0)
            {
                line.Status = (int)RepairOrderLineStatus.Pending;
                dbContext.RepairOrderLabor.Add(line);
            }
        }

        foreach (var input in partInputs.Where(input => !input.IsDeleted))
        {
            ValidateLineInput(input);
            var line = input.LineId > 0
                ? partEntities.FirstOrDefault(candidate => candidate.Id == input.LineId)
                    ?? throw new InvalidOperationException("One part line no longer belongs to this estimate.")
                : new RepairOrderPart
                {
                    RepairOrderId = estimate.RepairOrderId,
                    EstimateId = estimate.Id,
                    CreatedAt = now,
                    EncodedBy = userId
                };

            var partId = input.IsCustomOrSpecial
                ? null
                : input.PartId ?? line.PartId;
            line.PartId = partId;
            line.IsSpecialOrder = partId is null;
            line.Description = input.Description.Trim();
            line.Quantity = (int)input.Quantity;
            line.UnitPrice = input.UnitPrice;
            line.LineTotal = null;
            line.IsDeleted = false;
            line.EncodedBy = userId;
            line.UpdatedAt = now;

            if (input.LineId <= 0)
            {
                line.Status = (int)RepairOrderLineStatus.Pending;
                dbContext.RepairOrderParts.Add(line);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void ValidateLineInput(EstimateLineInput input)
    {
        var description = input.Description?.Trim() ?? string.Empty;
        if (description.Length == 0 || description.Length > 255)
        {
            throw new InvalidOperationException("Each estimate line needs a description up to 255 characters.");
        }

        if (input.Quantity <= 0)
        {
            throw new InvalidOperationException("Estimate line quantity or hours must be greater than zero.");
        }

        if (input.IsLabor && input.Quantity > 999.99m)
        {
            throw new InvalidOperationException("Labor hours cannot exceed 999.99.");
        }

        if (!input.IsLabor && input.Quantity != Math.Floor(input.Quantity))
        {
            throw new InvalidOperationException("Part quantities must be whole numbers.");
        }
    }

    private static int NormalizeLineStatus(int status) =>
        status == (int)RepairOrderLineStatus.Approved ||
        status == (int)RepairOrderLineStatus.Declined
            ? status
            : (int)RepairOrderLineStatus.Pending;

    private async Task<SaveEstimateResult> ApplyPricingAsync(
        AppDbContext dbContext,
        Estimate estimate,
        SaveEstimateRequest request,
        int userId,
        int branchId,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        await ApplyLineChangesAsync(
            dbContext,
            estimate,
            request.Lines,
            userId,
            now,
            cancellationToken);

        if (request.DiscountAmount < 0)
        {
            throw new InvalidOperationException("The discount cannot be negative.");
        }

        var laborInputs = (request.LaborPrices ?? Array.Empty<EstimateLinePriceInput>())
            .GroupBy(input => input.LineId)
            .ToDictionary(group => group.Key, group => group.Last().UnitPrice);
        var partInputs = (request.PartPrices ?? Array.Empty<EstimateLinePriceInput>())
            .GroupBy(input => input.LineId)
            .ToDictionary(group => group.Key, group => group.Last().UnitPrice);

        if (laborInputs.Values.Concat(partInputs.Values).Any(value => value is < 0))
        {
            throw new InvalidOperationException("Line prices cannot be negative.");
        }

        var laborLines = await dbContext.RepairOrderLabor
            .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
            .ToListAsync(cancellationToken);

        var serviceIds = laborLines
            .Where(line => line.ServiceId is not null)
            .Select(line => line.ServiceId!.Value)
            .Distinct()
            .ToList();

        var serviceRates = serviceIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await dbContext.Services
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(service => serviceIds.Contains(service.Id))
                .ToDictionaryAsync(service => service.Id, service => service.LaborRate, cancellationToken);

        var partIds = partLines
            .Where(line => line.PartId is not null)
            .Select(line => line.PartId!.Value)
            .Distinct()
            .ToList();

        var partPrices = partIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await dbContext.Parts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(part => partIds.Contains(part.Id))
                .ToDictionaryAsync(part => part.Id, part => part.SellingPrice, cancellationToken);

        var needsPricing = 0;

        foreach (var line in laborLines)
        {
            if (laborInputs.TryGetValue(line.Id, out var submittedRate))
            {
                line.LaborRate = submittedRate;
            }
            else if (line.LaborRate is null &&
                     line.ServiceId is not null &&
                     serviceRates.TryGetValue(line.ServiceId.Value, out var catalogRate))
            {
                line.LaborRate = catalogRate;
            }

            line.LineTotal = line.LaborRate is null
                ? null
                : Round(line.EstimatedHours * line.LaborRate.Value);
            line.UpdatedAt = now;

            if (line.LaborRate is null or <= 0)
            {
                needsPricing++;
            }
        }

        foreach (var line in partLines)
        {
            if (partInputs.TryGetValue(line.Id, out var submittedPrice))
            {
                line.UnitPrice = submittedPrice;
            }
            else if (line.UnitPrice is null &&
                     line.PartId is not null &&
                     partPrices.TryGetValue(line.PartId.Value, out var catalogPrice))
            {
                line.UnitPrice = catalogPrice;
            }

            line.LineTotal = line.UnitPrice is null
                ? null
                : Round(line.Quantity * line.UnitPrice.Value);
            line.UpdatedAt = now;

            if (line.UnitPrice is null or <= 0)
            {
                needsPricing++;
            }
        }

        var laborSubtotal = Round(laborLines.Sum(line => line.LineTotal ?? 0m));
        var partsSubtotal = Round(partLines.Sum(line => line.LineTotal ?? 0m));
        var subtotal = laborSubtotal + partsSubtotal;

        var requestedDiscount = Round(request.DiscountAmount);
        var discountReason = request.DiscountReason?.Trim();

        if (discountReason?.Length > 255)
        {
            throw new InvalidOperationException("The discount reason must be 255 characters or fewer.");
        }

        var revisionReason = request.RevisionReason?.Trim();

        if (revisionReason?.Length > 255)
        {
            throw new InvalidOperationException("The revision reason must be 255 characters or fewer.");
        }

        if (revisionReason is not null)
        {
            estimate.RevisionReason = revisionReason.Length == 0 ? null : revisionReason;
        }

        if (requestedDiscount > 0 && string.IsNullOrWhiteSpace(discountReason))
        {
            throw new InvalidOperationException("Enter a reason for the discount.");
        }

        if (requestedDiscount == 0)
        {
            discountReason = null;
        }

        var discountThreshold = Round(subtotal * EstimatePolicy.DiscountApprovalPercent / 100m);
        var approvalRequested = requestedDiscount > discountThreshold;
        var discountToApply = requestedDiscount;

        if (approvalRequested)
        {
            var alreadyRequested = await dbContext.ApprovalRequests.AnyAsync(
                approval =>
                    approval.ReferenceId == estimate.Id &&
                    approval.RequestType == ApprovalRequestTypes.EstimateDiscount &&
                    approval.Status == ApprovalRequestStatus.Pending,
                cancellationToken);

            if (!alreadyRequested)
            {
                dbContext.ApprovalRequests.Add(new ApprovalRequest
                {
                    BranchId = branchId,
                    RequestType = ApprovalRequestTypes.EstimateDiscount,
                    ReferenceType = ApprovalReferenceTypes.Estimate,
                    ReferenceId = estimate.Id,
                    Amount = requestedDiscount,
                    Reason = "Large discount",
                    RequestedBy = userId,
                    Status = ApprovalRequestStatus.Pending,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        if (discountToApply > subtotal)
        {
            discountToApply = subtotal;
        }

        var taxable = subtotal - discountToApply;
        var vatAmount = Round(taxable * EstimatePolicy.VatRate / 100m);
        var total = taxable + vatAmount;

        estimate.PartsSubtotal = partsSubtotal;
        estimate.LaborSubtotal = laborSubtotal;
        estimate.DiscountAmount = discountToApply;
        estimate.DiscountReason = discountReason;
        estimate.VatRate = EstimatePolicy.VatRate;
        estimate.VatAmount = vatAmount;
        estimate.TotalAmount = total;
        estimate.PreparedBy = userId;
        estimate.UpdatedAt = now;

        var message = approvalRequested
            ? $"The discount of {requestedDiscount:N2} is above {EstimatePolicy.DiscountApprovalPercent:0.##}% of the subtotal. " +
              "It was applied to the draft, but a Branch Manager must approve it before the estimate can be sent."
            : "Estimate pricing saved.";

        return new SaveEstimateResult(estimate, approvalRequested, needsPricing, message);
    }

    private async Task<RepairOrder> LoadRepairOrderAsync(
        AppDbContext dbContext,
        int repairOrderId,
        int branchId,
        CancellationToken cancellationToken)
    {
        var repairOrder = await dbContext.RepairOrders
            .FirstOrDefaultAsync(order => order.Id == repairOrderId, cancellationToken)
            ?? throw new InvalidOperationException("The repair order was not found.");

        if (repairOrder.BranchId != branchId)
        {
            throw new UnauthorizedAccessException(
                "You can only price repair orders in your branch.");
        }

        return repairOrder;
    }

    private static Task<Estimate?> LoadLatestEstimateAsync(
        AppDbContext dbContext,
        int repairOrderId,
        CancellationToken cancellationToken) =>
        dbContext.Estimates
            .Where(estimate => estimate.RepairOrderId == repairOrderId)
            .OrderByDescending(estimate => estimate.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
