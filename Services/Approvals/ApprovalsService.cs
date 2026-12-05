using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using PurchaseOrderEntity = AutoServe.Entities.Part.PurchaseOrder;
using RefundVoidEntity = AutoServe.Entities.Billing.RefundVoid;

namespace AutoServe.Services.Approvals;

public sealed record ApprovalInboxFilter(
    int? BranchId,
    int? RequestType,
    string? Search,
    int Page,
    int PageSize,
    int? Status = null,
    bool SelfApprovedOnly = false);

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
    int StockAdjustments,
    int PosDiscounts,
    int Voids,
    int Refunds);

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
    bool CanDecide,
    bool IsSelfApproved,
    bool IsOwnRequest,
    int Status)
{
    public bool IsPurchaseOrder => RequestType == ApprovalRequestTypes.PurchaseOrder;

    public bool IsStockAdjustment => RequestType == ApprovalRequestTypes.StockAdjustment;

    public bool IsPosDiscount => RequestType == ApprovalRequestTypes.POSDiscount;

    public bool IsEstimateDiscount => RequestType == ApprovalRequestTypes.EstimateDiscount;

    public bool IsVoid => RequestType == ApprovalRequestTypes.VoidInvoice;

    public bool IsRefund => RequestType == ApprovalRequestTypes.Refund;

    public string OpenHref => RequestType switch
    {
        ApprovalRequestTypes.PurchaseOrder => $"/purchase-orders/{ReferenceId}",
        ApprovalRequestTypes.POSDiscount => "/pos/transactions",
        ApprovalRequestTypes.EstimateDiscount => $"/estimates/{ReferenceId}",
        ApprovalRequestTypes.VoidInvoice => $"/invoices/{ReferenceId}",
        ApprovalRequestTypes.Refund => $"/invoices/{ReferenceId}",
        _ => "/stock-movements"
    };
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
            ApprovalRequestTypes.POSDiscount => "POS discount",
            ApprovalRequestTypes.VoidInvoice => "Void invoice",
            ApprovalRequestTypes.Refund => "Refund",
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
    private static readonly int[] InboxRequestTypes =
    {
        ApprovalRequestTypes.EstimateDiscount,
        ApprovalRequestTypes.PurchaseOrder,
        ApprovalRequestTypes.StockAdjustment,
        ApprovalRequestTypes.POSDiscount,
        ApprovalRequestTypes.VoidInvoice,
        ApprovalRequestTypes.Refund
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IStockService _stockService;
    private readonly IPurchaseOrderService _purchaseOrderService;
    private readonly IRefundVoidService _refundVoidService;

    public ApprovalsService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IStockService stockService,
        IPurchaseOrderService purchaseOrderService,
        IRefundVoidService refundVoidService)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _stockService = stockService;
        _purchaseOrderService = purchaseOrderService;
        _refundVoidService = refundVoidService;
    }

    public async Task<ApprovalInboxContext> GetContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureDecider();

        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        return new ApprovalInboxContext(
            branch.Name,
            branch.BranchCode,
            false,
            new List<ApprovalInboxBranchOption>
            {
                new(branch.Id, branch.Name, branch.BranchCode, true)
            });
    }

    public async Task<ApprovalInboxStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        EnsureDecider();

        var scopedBranchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = PendingInboxQuery(dbContext)
            .Where(request => request.BranchId == scopedBranchId);

        var purchaseOrders = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.PurchaseOrder,
            cancellationToken);
        var stockAdjustments = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.StockAdjustment,
            cancellationToken);
        var posDiscounts = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.POSDiscount,
            cancellationToken);
        var voids = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.VoidInvoice,
            cancellationToken);
        var refunds = await query.CountAsync(
            request => request.RequestType == ApprovalRequestTypes.Refund,
            cancellationToken);

        return new ApprovalInboxStats(
            purchaseOrders + stockAdjustments + posDiscounts + voids + refunds,
            purchaseOrders,
            stockAdjustments,
            posDiscounts,
            voids,
            refunds);
    }

    public async Task<ApprovalInboxPage> GetPendingAsync(
        ApprovalInboxFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureDecider();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var branchId = RequireBranchId();
        var status = filter.Status ?? ApprovalRequestStatus.Pending;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request =>
                request.BranchId == branchId &&
                request.Status == status &&
                InboxRequestTypes.Contains(request.RequestType))
            .Include(request => request.Branch)
            .Include(request => request.Part)
            .Include(request => request.RequestedByUser)
            .AsQueryable();

        if (filter.SelfApprovedOnly)
        {
            query = query.Where(request => request.IsSelfApproved);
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

        var invoices = await LoadInvoicesAsync(
            dbContext,
            requests,
            cancellationToken);

        var viewerId = _currentUser.UserId;
        var search = filter.Search?.Trim();

        var rows = requests
            .Select(request => ToRow(request, purchaseOrders, invoices, viewerId, status))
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
        EnsureApprover(approval);
        EnsureSameBranch(approval);

        if (approval.RequestType is ApprovalRequestTypes.POSDiscount
            or ApprovalRequestTypes.EstimateDiscount)
        {
            await DecideSimpleAsync(approval, remarks, approve: true, cancellationToken);
            return;
        }

        if (approval.RequestType is ApprovalRequestTypes.VoidInvoice or ApprovalRequestTypes.Refund)
        {
            await _refundVoidService.ApproveAsync(approval.Id, remarks, cancellationToken);
            return;
        }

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
        EnsureApprover(approval);
        EnsureSameBranch(approval);
        var trimmed = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        if (approval.RequestType is ApprovalRequestTypes.POSDiscount
            or ApprovalRequestTypes.EstimateDiscount)
        {
            if (trimmed is null)
            {
                throw new InvalidOperationException(
                    "Enter a reason for rejecting the request.");
            }

            await DecideSimpleAsync(approval, trimmed, approve: false, cancellationToken);
            return;
        }

        if (approval.RequestType is ApprovalRequestTypes.VoidInvoice or ApprovalRequestTypes.Refund)
        {
            await _refundVoidService.RejectAsync(approval.Id, trimmed, cancellationToken);
            return;
        }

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

    private async Task DecideSimpleAsync(
        ApprovalRequest approval,
        string? remarks,
        bool approve,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var request = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(candidate => candidate.Id == approval.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Approval request #{approval.Id} was not found.");

        if (request.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        var now = DateTime.UtcNow;
        var selfApproved = request.RequestedBy == _currentUser.UserId;

        request.Status = approve
            ? ApprovalRequestStatus.Approved
            : ApprovalRequestStatus.Rejected;
        request.DecidedBy = _currentUser.UserId;
        request.DecidedAt = now;
        request.DecisionRemarks = string.IsNullOrWhiteSpace(remarks) ? string.Empty : remarks.Trim();
        request.IsSelfApproved = approve && selfApproved;
        request.UpdatedAt = now;

        var typeText = ApprovalInboxText.RequestTypeText(request.RequestType);
        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = request.BranchId,
            UserId = _currentUser.UserId ?? 0,
            Action = approve
                ? (selfApproved ? "SelfApproved" : "Approved")
                : "Rejected",
            TableName = "ApprovalRequests",
            RecordId = request.Id,
            RecordLabel = $"#{request.Id}",
            Description = approve
                ? $"{typeText} request #{request.Id} approved" +
                  (selfApproved ? " by the requester (self-approved)." : ".")
                : $"{typeText} request #{request.Id} rejected.",
            NewValues = $"{{\"Status\":\"{(approve ? "Approved" : "Rejected")}\",\"IsSelfApproved\":{(request.IsSelfApproved ? "true" : "false")},\"DecidedBy\":{request.DecidedBy}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string JsonEncode(string? value) =>
        value is null ? "null" : "\"" + value.Replace("\"", "\\\"") + "\"";

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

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
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var approval = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Include(request => request.RequestedByUser)
                .ThenInclude(user => user!.Role)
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

        if (!InboxRequestTypes.Contains(approval.RequestType))
        {
            throw new InvalidOperationException(
                $"{ApprovalInboxText.RequestTypeText(approval.RequestType)} requests are not decided in the approvals inbox.");
        }

        return approval;
    }

    private void EnsureApprover(ApprovalRequest approval)
    {
        var roleName = _currentUser.RoleName;

        if (!string.Equals(roleName, RoleNames.BranchManager, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Branch Manager can decide branch approval requests.");
        }

        var permission = approval.RequestType switch
        {
            ApprovalRequestTypes.VoidInvoice => Permissions.ApprovalsApproveVoid,
            ApprovalRequestTypes.Refund => Permissions.ApprovalsApproveRefund,
            ApprovalRequestTypes.POSDiscount or ApprovalRequestTypes.EstimateDiscount =>
                Permissions.ApprovalsApproveDiscount,
            ApprovalRequestTypes.PurchaseOrder => Permissions.ApprovalsApprovePurchaseOrder,
            ApprovalRequestTypes.StockAdjustment => Permissions.ApprovalsApproveStockAdjustment,
            _ => throw new InvalidOperationException(
                $"{ApprovalInboxText.RequestTypeText(approval.RequestType)} requests are not decided in the approvals inbox.")
        };

        _currentUser.EnsurePermission(permission);
    }

    private void EnsureSameBranch(ApprovalRequest approval)
    {
        if (approval.BranchId != RequireBranchId())
        {
            throw new UnauthorizedAccessException(
                "You can only decide requests raised in your own branch.");
        }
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

    private static async Task<Dictionary<int, Invoice>> LoadInvoicesAsync(
        AppDbContext dbContext,
        IReadOnlyList<ApprovalRequest> requests,
        CancellationToken cancellationToken)
    {
        var ids = requests
            .Where(request => request.RequestType is ApprovalRequestTypes.VoidInvoice or ApprovalRequestTypes.Refund)
            .Select(request => request.ReferenceId)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<int, Invoice>();
        }

        return await dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Customer)
            .Include(invoice => invoice.RepairOrder)
            .Where(invoice => ids.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
    }

    private static ApprovalInboxRow ToRow(
        ApprovalRequest request,
        IReadOnlyDictionary<int, PurchaseOrderEntity> purchaseOrders,
        IReadOnlyDictionary<int, Invoice> invoices,
        int? viewerId,
        int status)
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
        else if ((request.RequestType == ApprovalRequestTypes.VoidInvoice ||
                  request.RequestType == ApprovalRequestTypes.Refund) &&
                 invoices.TryGetValue(request.ReferenceId, out var invoice))
        {
            referenceLabel = invoice.InvoiceNo;
            detail = $"{invoice.Customer?.Name ?? "Unknown customer"} · " +
                (invoice.RepairOrder is not null ? invoice.RepairOrder.RoNumber : "POS sale");
        }
        else if (request.RequestType == ApprovalRequestTypes.EstimateDiscount)
        {
            referenceLabel = $"Estimate #{request.ReferenceId}";
            detail = "Large estimate discount";
        }
        else if (request.RequestType == ApprovalRequestTypes.POSDiscount)
        {
            referenceLabel = $"POS #{request.ReferenceId}";
            detail = "Large POS discount";
        }
        else
        {
            referenceLabel = request.Part?.PartNo ?? "—";

            var change = request.QuantityChange ?? 0;
            var movementType = StockMovementText.MovementTypeLabel(request.MovementType ?? 0);

            detail = $"{request.Part?.Name ?? "Unknown part"} · " +
                $"{movementType} {(change > 0 ? "+" : string.Empty)}{change}";
        }

        var isOwnRequest = viewerId is not null && request.RequestedBy == viewerId;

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
            status == ApprovalRequestStatus.Pending,
            request.IsSelfApproved,
            isOwnRequest,
            request.Status);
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

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureDecider()
    {
        var roleName = _currentUser.RoleName;

        if (!string.Equals(roleName, RoleNames.BranchManager, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Branch Manager can use the approvals queue.");
        }

        _currentUser.EnsurePermission(Permissions.ApprovalsView);
    }
}
