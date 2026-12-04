using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using PurchaseOrderEntity = AutoServe.Entities.Part.PurchaseOrder;

namespace AutoServe.Services.Approvals;

public sealed record ApprovalInboxFilter(
    int? BranchId,
    int? RequestType,
    string? Search,
    int Page,
    int PageSize);

public sealed record ApprovalInboxBranchOption(
    int Id,
    string Name,
    string BranchCode,
    bool IsCurrent);

public sealed record ApprovalInboxContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    IReadOnlyList<ApprovalInboxBranchOption> Branches);

public sealed record ApprovalInboxStats(
    int Total,
    int PurchaseOrders,
    int StockAdjustments);

public sealed record ApprovalInboxRow(
    int Id,
    int RequestType,
    string RequestTypeText,
    int ReferenceId,
    string BranchName,
    string BranchCode,
    string ReferenceLabel,
    string Detail,
    decimal Amount,
    string Reason,
    string RequestedByName,
    DateTime CreatedAt,
    bool CanDecide)
{
    public bool IsPurchaseOrder => RequestType == ApprovalRequestTypes.PurchaseOrder;

    public bool IsStockAdjustment => RequestType == ApprovalRequestTypes.StockAdjustment;

    public string OpenHref => IsPurchaseOrder
        ? $"/purchase-orders/{ReferenceId}"
        : "/stock-movements";
}

public sealed record ApprovalInboxPage(
    IReadOnlyList<ApprovalInboxRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public static class ApprovalInboxText
{
    public static string RequestTypeText(int requestType) =>
        requestType switch
        {
            ApprovalRequestTypes.PurchaseOrder => "Purchase order",
            ApprovalRequestTypes.StockAdjustment => "Stock adjustment",
            ApprovalRequestTypes.EstimateDiscount => "Estimate discount",
            _ => "Request"
        };
}

public interface IApprovalsService
{
    Task<ApprovalInboxContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<ApprovalInboxStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default);

    Task<ApprovalInboxPage> GetPendingAsync(
        ApprovalInboxFilter filter,
        CancellationToken cancellationToken = default);

    Task ApproveAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task RejectAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default);
}

public sealed class ApprovalsService : IApprovalsService
{
    private static readonly string[] ApproverRoles =
    {
        RoleNames.Administrator,
        "Owner"
    };

    private static readonly int[] InboxRequestTypes =
    {
        ApprovalRequestTypes.PurchaseOrder,
        ApprovalRequestTypes.StockAdjustment
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IStockService _stockService;
    private readonly IPurchaseOrderService _purchaseOrderService;

    public ApprovalsService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IStockService stockService,
        IPurchaseOrderService purchaseOrderService)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _stockService = stockService;
        _purchaseOrderService = purchaseOrderService;
    }

    public async Task<ApprovalInboxContext> GetContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureDecider();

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
                .Select(candidate => new ApprovalInboxBranchOption(
                    candidate.Id,
                    candidate.Name,
                    candidate.BranchCode,
                    candidate.Id == branchId))
                .ToListAsync(cancellationToken)
            : new List<ApprovalInboxBranchOption>
            {
                new(branch.Id, branch.Name, branch.BranchCode, true)
            };

        return new ApprovalInboxContext(
            canSelectBranch ? "All branches" : branch.Name,
            canSelectBranch ? "ALL" : branch.BranchCode,
            canSelectBranch,
            branches);
    }

    public async Task<ApprovalInboxStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        EnsureDecider();

        var (scopedBranchId, _) = ResolveBranchScope(branchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = PendingInboxQuery(dbContext);

        if (scopedBranchId is int id)
        {
            query = query.Where(request => request.BranchId == id);
        }

        var purchaseOrders = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.PurchaseOrder,
            cancellationToken);
        var stockAdjustments = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.StockAdjustment,
            cancellationToken);

        return new ApprovalInboxStats(
            purchaseOrders + stockAdjustments,
            purchaseOrders,
            stockAdjustments);
    }

    public async Task<ApprovalInboxPage> GetPendingAsync(
        ApprovalInboxFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureDecider();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var (scopedBranchId, _) = ResolveBranchScope(filter.BranchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = PendingInboxQuery(dbContext)
            .Include(request => request.Branch)
            .Include(request => request.Part)
            .Include(request => request.RequestedByUser)
            .AsQueryable();

        if (scopedBranchId is int branchId)
        {
            query = query.Where(request => request.BranchId == branchId);
        }

        if (filter.RequestType is int requestType)
        {
            query = query.Where(request => request.RequestType == requestType);
        }

        var requests = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .ToListAsync(cancellationToken);

        var purchaseOrders = await LoadPurchaseOrdersAsync(
            dbContext,
            requests,
            cancellationToken);

        var viewerId = _currentUser.UserId;
        var search = filter.Search?.Trim();

        var rows = requests
            .Select(request => ToRow(request, purchaseOrders, viewerId))
            .Where(row => MatchesSearch(row, search))
            .ToList();

        var totalCount = rows.Count;

        var items = rows
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new ApprovalInboxPage(items, totalCount, page, pageSize);
    }

    public async Task ApproveAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var approval = await LoadPendingAsync(approvalRequestId, cancellationToken);

        switch (approval.RequestType)
        {
            case ApprovalRequestTypes.PurchaseOrder:
                await _purchaseOrderService.ApproveAsync(
                    approval.ReferenceId,
                    remarks,
                    cancellationToken);
                break;

            case ApprovalRequestTypes.StockAdjustment:
                await _stockService.ApproveAsync(
                    approval.Id,
                    remarks,
                    cancellationToken);
                break;

            default:
                throw new InvalidOperationException(
                    $"{ApprovalInboxText.RequestTypeText(approval.RequestType)} requests are not decided in the approvals inbox.");
        }
    }

    public async Task RejectAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var approval = await LoadPendingAsync(approvalRequestId, cancellationToken);
        var trimmed = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        switch (approval.RequestType)
        {
            case ApprovalRequestTypes.PurchaseOrder:
                if (trimmed is null)
                {
                    throw new InvalidOperationException(
                        "Enter a reason for rejecting the purchase request.");
                }

                await _purchaseOrderService.RejectAsync(
                    approval.ReferenceId,
                    trimmed,
                    cancellationToken);
                break;

            case ApprovalRequestTypes.StockAdjustment:
                await _stockService.RejectAsync(
                    approval.Id,
                    trimmed,
                    cancellationToken);
                break;

            default:
                throw new InvalidOperationException(
                    $"{ApprovalInboxText.RequestTypeText(approval.RequestType)} requests are not decided in the approvals inbox.");
        }
    }

    private static IQueryable<ApprovalRequest> PendingInboxQuery(AppDbContext dbContext) =>
        dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request =>
                request.Status == ApprovalRequestStatus.Pending &&
                InboxRequestTypes.Contains(request.RequestType));

    private async Task<ApprovalRequest> LoadPendingAsync(
        int approvalRequestId,
        CancellationToken cancellationToken)
    {
        var approverId = RequireUserId();
        EnsureDecider();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var approval = await dbContext.ApprovalRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(
                request => request.Id == approvalRequestId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Approval request #{approvalRequestId} was not found.");

        if (approval.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException(
                "This request has already been decided.");
        }

        if (approval.RequestType is not (ApprovalRequestTypes.PurchaseOrder or
            ApprovalRequestTypes.StockAdjustment))
        {
            throw new InvalidOperationException(
                $"{ApprovalInboxText.RequestTypeText(approval.RequestType)} requests are not decided in the approvals inbox.");
        }

        if (approval.RequestedBy == approverId)
        {
            throw new UnauthorizedAccessException(
                "You cannot decide your own request.");
        }

        return approval;
    }

    private static async Task<Dictionary<int, PurchaseOrderEntity>> LoadPurchaseOrdersAsync(
        AppDbContext dbContext,
        IReadOnlyList<ApprovalRequest> requests,
        CancellationToken cancellationToken)
    {
        var ids = requests
            .Where(request => request.RequestType == ApprovalRequestTypes.PurchaseOrder)
            .Select(request => request.ReferenceId)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<int, PurchaseOrderEntity>();
        }

        return await dbContext.PurchaseOrders
            .AsNoTracking()
            .Include(order => order.Supplier)
            .Include(order => order.Items)
            .Where(order => ids.Contains(order.Id))
            .ToDictionaryAsync(order => order.Id, cancellationToken);
    }

    private static ApprovalInboxRow ToRow(
        ApprovalRequest request,
        IReadOnlyDictionary<int, PurchaseOrderEntity> purchaseOrders,
        int? viewerId)
    {
        string referenceLabel;
        string detail;

        if (request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
            purchaseOrders.TryGetValue(request.ReferenceId, out var order))
        {
            referenceLabel = order.PoNumber;
            detail = $"{order.Supplier?.Name ?? "Unknown supplier"} · " +
                $"{order.Items.Count} item{(order.Items.Count == 1 ? string.Empty : "s")}";
        }
        else if (request.RequestType == ApprovalRequestTypes.PurchaseOrder)
        {
            referenceLabel = $"PO #{request.ReferenceId}";
            detail = "Purchase order";
        }
        else
        {
            referenceLabel = request.Part?.PartNo ?? "—";

            var change = request.QuantityChange ?? 0;
            var movementType = StockMovementText.MovementTypeLabel(request.MovementType ?? 0);

            detail = $"{request.Part?.Name ?? "Unknown part"} · " +
                $"{movementType} {(change > 0 ? "+" : string.Empty)}{change}";
        }

        return new ApprovalInboxRow(
            request.Id,
            request.RequestType,
            ApprovalInboxText.RequestTypeText(request.RequestType),
            request.ReferenceId,
            request.Branch?.Name ?? "Unknown branch",
            request.Branch?.BranchCode ?? string.Empty,
            referenceLabel,
            detail,
            request.Amount,
            request.Reason,
            request.RequestedByUser?.FullName ?? "Unknown user",
            request.CreatedAt,
            viewerId is null || request.RequestedBy != viewerId);
    }

    private static bool MatchesSearch(ApprovalInboxRow row, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        static bool Has(string? value, string term) =>
            !string.IsNullOrWhiteSpace(value) &&
            value.Contains(term, StringComparison.OrdinalIgnoreCase);

        return Has(row.ReferenceLabel, search) ||
            Has(row.Detail, search) ||
            Has(row.Reason, search) ||
            Has(row.RequestedByName, search) ||
            Has(row.BranchName, search) ||
            Has(row.BranchCode, search);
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

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureDecider()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !ApproverRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only the Owner or an Administrator can use the approvals inbox.");
        }

        _currentUser.EnsurePermission(Permissions.ApprovalsView);
    }
}
