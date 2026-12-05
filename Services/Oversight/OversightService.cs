using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.PointOfSale;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Approvals;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using PurchaseOrderEntity = AutoServe.Entities.Part.PurchaseOrder;

namespace AutoServe.Services.Oversight;

public sealed record OversightFilter(
    int? BranchId,
    int? RequestType,
    bool SelfApprovedOnly,
    int Page,
    int PageSize,
    int? Status = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    string? Search = null);

public sealed record OversightBranchOption(int Id, string Name, string BranchCode);

public sealed record OversightSummary(
    int WaitingCount,
    int? OldestWaitingDays,
    int SelfApprovedCount,
    decimal SelfApprovedAmount,
    int VoidCount,
    int RefundCount,
    decimal VoidsAndRefundsAmount,
    int DiscountAndAdjustmentCount,
    decimal DiscountsAndAdjustmentsAmount);

public sealed record OversightRow(
    int Id,
    int RequestType,
    string RequestTypeText,
    int ReferenceId,
    string BranchName,
    string BranchCode,
    string ReferenceLabel,
    decimal Amount,
    string Reason,
    string RequestedByName,
    string? DecidedByName,
    int Status,
    string StatusText,
    bool IsSelfApproved,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    string? DetailHref = null,
    string? DetailSummary = null,
    string? DecisionRemarks = null);

public sealed record OversightPage(
    IReadOnlyList<OversightRow> Items,
    int TotalCount,
    int Page,
    int PageSize,
    OversightSummary Summary);

public interface IOversightService
{
    Task<IReadOnlyList<OversightBranchOption>> GetBranchesAsync(
        CancellationToken cancellationToken = default);

    Task<OversightPage> GetPageAsync(
        OversightFilter filter,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only exception review for Owner / Admin. It never decides anything.
/// </summary>
public sealed class OversightService : IOversightService
{
    private static readonly int[] ExceptionTypes =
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

    public OversightService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<OversightBranchOption>> GetBranchesAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Branches
            .AsNoTracking()
            .Where(branch => !branch.IsDeleted)
            .OrderBy(branch => branch.Name)
            .Select(branch => new OversightBranchOption(branch.Id, branch.Name, branch.BranchCode))
            .ToListAsync(cancellationToken);
    }

    public async Task<OversightPage> GetPageAsync(
        OversightFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request => ExceptionTypes.Contains(request.RequestType))
            .Include(request => request.Branch)
            .Include(request => request.Part)
            .Include(request => request.RequestedByUser)
            .Include(request => request.DecidedByUser)
            .AsQueryable();

        if (filter.BranchId is > 0)
        {
            query = query.Where(request => request.BranchId == filter.BranchId);
        }

        if (filter.RequestType is int requestType)
        {
            query = query.Where(request => request.RequestType == requestType);
        }

        if (filter.Status is int status)
        {
            query = query.Where(request => request.Status == status);
        }

        if (filter.SelfApprovedOnly)
        {
            query = query.Where(request => request.IsSelfApproved);
        }

        if (filter.FromDate is DateTime fromDate)
        {
            var start = DateTime.SpecifyKind(fromDate.Date, DateTimeKind.Local).ToUniversalTime();
            query = query.Where(request => request.CreatedAt >= start);
        }

        if (filter.ToDate is DateTime toDate)
        {
            var end = DateTime.SpecifyKind(toDate.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
            query = query.Where(request => request.CreatedAt < end);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";
            query = query.Where(request =>
                EF.Functions.Like(request.Reason, pattern) ||
                (request.DecisionRemarks != null && EF.Functions.Like(request.DecisionRemarks, pattern)) ||
                (request.RequestedByUser != null && EF.Functions.Like(request.RequestedByUser.FullName, pattern)) ||
                (request.DecidedByUser != null && EF.Functions.Like(request.DecidedByUser.FullName, pattern)) ||
                (request.Part != null && (
                    EF.Functions.Like(request.Part.Name, pattern) ||
                    EF.Functions.Like(request.Part.PartNo, pattern))));
        }

        var filteredMetrics = await query
            .Select(request => new
            {
                request.RequestType,
                request.Status,
                request.IsSelfApproved,
                request.Amount,
                request.QuantityChange,
                PartCostPrice = request.Part != null ? request.Part.CostPrice : 0m,
                request.CreatedAt
            })
            .ToListAsync(cancellationToken);

        decimal EffectiveAmount(int type, decimal amount, int? qtyChange, decimal partCost)
        {
            if (type == ApprovalRequestTypes.StockAdjustment && amount <= 0m && qtyChange is int qty)
            {
                return Math.Round(Math.Abs(qty) * partCost, 2, MidpointRounding.AwayFromZero);
            }

            return amount;
        }

        var waiting = filteredMetrics.Where(m => m.Status == ApprovalRequestStatus.Pending).ToList();
        int? oldestWaitingDays = waiting.Count == 0
            ? null
            : (int)Math.Max(0, (DateTime.UtcNow - waiting.Min(m => m.CreatedAt)).TotalDays);

        var selfApproved = filteredMetrics.Where(m => m.IsSelfApproved).ToList();
        var voids = filteredMetrics.Where(m => m.RequestType == ApprovalRequestTypes.VoidInvoice).ToList();
        var refunds = filteredMetrics.Where(m => m.RequestType == ApprovalRequestTypes.Refund).ToList();
        var discountsAndAdj = filteredMetrics
            .Where(m => m.RequestType is ApprovalRequestTypes.EstimateDiscount
                or ApprovalRequestTypes.POSDiscount
                or ApprovalRequestTypes.StockAdjustment)
            .ToList();

        var summary = new OversightSummary(
            waiting.Count,
            oldestWaitingDays,
            selfApproved.Count,
            selfApproved.Sum(m => EffectiveAmount(m.RequestType, m.Amount, m.QuantityChange, m.PartCostPrice)),
            voids.Count,
            refunds.Count,
            voids.Sum(m => m.Amount) + refunds.Sum(m => m.Amount),
            discountsAndAdj.Count,
            discountsAndAdj.Sum(m => EffectiveAmount(m.RequestType, m.Amount, m.QuantityChange, m.PartCostPrice)));

        var totalCount = filteredMetrics.Count;

        var requests = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var orders = await LoadPurchaseOrdersAsync(dbContext, requests, cancellationToken);
        var invoices = await LoadInvoicesAsync(dbContext, requests, cancellationToken);
        var estimates = await LoadEstimatesAsync(dbContext, requests, cancellationToken);
        var posTransactions = await LoadPosTransactionsAsync(dbContext, requests, cancellationToken);

        var items = requests
            .Select(request => ToRow(request, orders, invoices, estimates, posTransactions))
            .ToList();

        return new OversightPage(items, totalCount, page, pageSize, summary);
    }

    private void EnsureViewer()
    {
        _currentUser.EnsurePermission(Permissions.OversightView);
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
            .Where(invoice => ids.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
    }

    private static async Task<Dictionary<int, Estimate>> LoadEstimatesAsync(
        AppDbContext dbContext,
        IReadOnlyList<ApprovalRequest> requests,
        CancellationToken cancellationToken)
    {
        var ids = requests
            .Where(request => request.RequestType == ApprovalRequestTypes.EstimateDiscount)
            .Select(request => request.ReferenceId)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<int, Estimate>();
        }

        return await dbContext.Estimates
            .AsNoTracking()
            .Where(estimate => ids.Contains(estimate.Id))
            .ToDictionaryAsync(estimate => estimate.Id, cancellationToken);
    }

    private static async Task<Dictionary<int, PosTransaction>> LoadPosTransactionsAsync(
        AppDbContext dbContext,
        IReadOnlyList<ApprovalRequest> requests,
        CancellationToken cancellationToken)
    {
        var ids = requests
            .Where(request => request.RequestType == ApprovalRequestTypes.POSDiscount && request.ReferenceId > 0)
            .Select(request => request.ReferenceId)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<int, PosTransaction>();
        }

        return await dbContext.PosTransactions
            .AsNoTracking()
            .Where(pos => ids.Contains(pos.Id))
            .ToDictionaryAsync(pos => pos.Id, cancellationToken);
    }

    private static OversightRow ToRow(
        ApprovalRequest request,
        IReadOnlyDictionary<int, PurchaseOrderEntity> orders,
        IReadOnlyDictionary<int, Invoice> invoices,
        IReadOnlyDictionary<int, Estimate> estimates,
        IReadOnlyDictionary<int, PosTransaction> posTransactions)
    {
        string referenceLabel;
        string? detailHref = null;
        string? detailSummary = null;

        switch (request.RequestType)
        {
            case ApprovalRequestTypes.PurchaseOrder:
                if (orders.TryGetValue(request.ReferenceId, out var order))
                {
                    referenceLabel = order.PoNumber;
                    detailHref = $"/purchase-orders/{order.Id}";
                }
                else
                {
                    referenceLabel = $"PO #{request.ReferenceId}";
                }
                break;

            case ApprovalRequestTypes.VoidInvoice:
            case ApprovalRequestTypes.Refund:
                if (invoices.TryGetValue(request.ReferenceId, out var invoice))
                {
                    referenceLabel = invoice.InvoiceNo;
                    detailHref = $"/invoices/{invoice.Id}";
                }
                else
                {
                    referenceLabel = $"Invoice #{request.ReferenceId}";
                }
                break;

            case ApprovalRequestTypes.EstimateDiscount:
                if (estimates.TryGetValue(request.ReferenceId, out var estimate))
                {
                    referenceLabel = estimate.EstimateNo;
                    detailHref = $"/estimates/{estimate.RepairOrderId}";
                }
                else
                {
                    referenceLabel = $"Estimate #{request.ReferenceId}";
                }
                break;

            case ApprovalRequestTypes.POSDiscount:
                if (request.ReferenceId > 0 && posTransactions.TryGetValue(request.ReferenceId, out var pos))
                {
                    referenceLabel = pos.PosNumber;
                    detailHref = $"/pos/transactions/{pos.Id}";
                }
                else
                {
                    referenceLabel = request.ReferenceId > 0 ? $"POS #{request.ReferenceId}" : "POS sale";
                }
                break;

            case ApprovalRequestTypes.StockAdjustment:
                referenceLabel = request.Part?.PartNo ?? $"Part #{request.PartId ?? request.ReferenceId}";
                if (request.Part is not null || request.QuantityChange is not null)
                {
                    var qty = request.QuantityChange ?? 0;
                    var qtyLabel = qty > 0 ? $"+{qty}" : qty.ToString();
                    detailSummary = $"{request.Part?.Name ?? "Part"} ({qtyLabel} units)";
                }
                break;

            default:
                referenceLabel = $"#{request.ReferenceId}";
                break;
        }

        var effectiveAmount = request.RequestType == ApprovalRequestTypes.StockAdjustment
            && request.Amount <= 0m
            && request.Part is not null
            && request.QuantityChange is int qtyChange
                ? Math.Round(Math.Abs(qtyChange) * request.Part.CostPrice, 2, MidpointRounding.AwayFromZero)
                : request.Amount;

        return new OversightRow(
            request.Id,
            request.RequestType,
            ApprovalInboxText.RequestTypeText(request.RequestType),
            request.ReferenceId,
            request.Branch?.Name ?? "Unknown branch",
            request.Branch?.BranchCode ?? string.Empty,
            referenceLabel,
            effectiveAmount,
            request.Reason,
            request.RequestedByUser?.FullName ?? "Unknown user",
            request.DecidedByUser?.FullName,
            request.Status,
            StatusText(request.Status),
            request.IsSelfApproved,
            request.CreatedAt,
            request.DecidedAt,
            detailHref,
            detailSummary,
            request.DecisionRemarks);
    }

    private static string StatusText(int status) => status switch
    {
        ApprovalRequestStatus.Pending => "Waiting",
        ApprovalRequestStatus.Approved => "Approved",
        ApprovalRequestStatus.Rejected => "Rejected",
        _ => "Unknown"
    };
}
