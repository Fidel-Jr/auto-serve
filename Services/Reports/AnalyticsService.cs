using AutoServe.Data;
using AutoServe.Entities.Billing;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Reports;

public sealed record AnalyticsFilter(
    int? BranchId,
    DateTime FromDate,
    DateTime ToDate);

public sealed record AnalyticsPoint(string Label, decimal Value);

public sealed record AnalyticsCountPoint(string Label, int Count);

public sealed record AnalyticsBranchComparison(
    string BranchName,
    decimal RepairOrderRevenue,
    decimal PosRevenue,
    int RepairOrderCount);

public sealed record AnalyticsResult(
    decimal TotalRevenue,
    decimal RepairOrderRevenue,
    decimal PosRevenue,
    int TotalRepairOrders,
    int CompletedRepairOrders,
    int TotalPosTransactions,
    IReadOnlyList<AnalyticsPoint> DailyRepairOrderRevenue,
    IReadOnlyList<AnalyticsPoint> DailyPosRevenue,
    IReadOnlyList<AnalyticsCountPoint> RepairOrdersByStatus,
    IReadOnlyList<AnalyticsPoint> TopServices,
    IReadOnlyList<AnalyticsPoint> TopParts,
    IReadOnlyList<AnalyticsBranchComparison> BranchComparisons);

public interface IAnalyticsService
{
    Task<SalesReportContext> GetContextAsync(CancellationToken cancellationToken = default);
    Task<AnalyticsResult> GetAnalyticsAsync(AnalyticsFilter filter, CancellationToken cancellationToken = default);
}

public sealed class AnalyticsService : IAnalyticsService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ICurrentUser _currentUser;

    public AnalyticsService(
        IDbContextFactory<AppDbContext> dbFactory,
        ICurrentUser currentUser)
    {
        _dbFactory = dbFactory;
        _currentUser = currentUser;
    }

    public async Task<SalesReportContext> GetContextAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.ReportsView);

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var branches = await db.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted)
            .OrderBy(b => b.Name)
            .Select(b => new SalesReportBranchOption(b.Id, b.Name, b.BranchCode))
            .ToListAsync(cancellationToken);

        if (canSelectBranch)
        {
            return new SalesReportContext("All Branches", "ALL", true, false, branches);
        }

        var currentBranch = branches.FirstOrDefault(b => b.Id == _currentUser.BranchId);
        return new SalesReportContext(
            currentBranch?.Name ?? "Branch",
            currentBranch?.BranchCode ?? "BR",
            false,
            false,
            branches);
    }

    public async Task<AnalyticsResult> GetAnalyticsAsync(
        AnalyticsFilter filter,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.ReportsView);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var fromDate = filter.FromDate.Date;
        var toDate = filter.ToDate.Date;
        var fromDateOnly = DateOnly.FromDateTime(fromDate);
        var toDateOnly = DateOnly.FromDateTime(toDate);
        var toExclusive = toDate.AddDays(1);

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var branchId = canSelectBranch ? filter.BranchId : _currentUser.BranchId;

        var invoicesQuery = db.Invoices
            .AsNoTracking()
            .Where(i => !i.IsDeleted
                && i.PaymentStatus != (int)InvoicePaymentStatus.Voided
                && i.InvoiceDate >= fromDateOnly
                && i.InvoiceDate <= toDateOnly);

        var roQuery = db.RepairOrders
            .AsNoTracking()
            .Where(r => !r.IsDeleted
                && r.CreatedAt >= fromDate
                && r.CreatedAt < toExclusive);

        if (branchId.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(i => i.BranchId == branchId.Value);
            roQuery = roQuery.Where(r => r.BranchId == branchId.Value);
        }

        var invoices = await invoicesQuery
            .Select(i => new { i.InvoiceDate, i.TotalAmount, i.BranchId, i.BillingType })
            .ToListAsync(cancellationToken);

        var repairOrders = await roQuery
            .Select(r => new { r.Status, r.BranchId })
            .ToListAsync(cancellationToken);

        var roInvoices = invoices.Where(i => i.BillingType != InvoicePolicy.BillingTypePosSale).ToList();
        var posInvoices = invoices.Where(i => i.BillingType == InvoicePolicy.BillingTypePosSale).ToList();

        // Daily trend
        var dailyRo = new List<AnalyticsPoint>();
        var dailyPos = new List<AnalyticsPoint>();
        for (var day = fromDateOnly; day <= toDateOnly; day = day.AddDays(1))
        {
            var label = day.ToString("MMM dd");
            dailyRo.Add(new AnalyticsPoint(label, roInvoices.Where(i => i.InvoiceDate == day).Sum(i => i.TotalAmount)));
            dailyPos.Add(new AnalyticsPoint(label, posInvoices.Where(i => i.InvoiceDate == day).Sum(i => i.TotalAmount)));
        }

        // RO pipeline by status
        var roByStatus = repairOrders
            .GroupBy(r => (RepairOrderStatus)r.Status)
            .Select(g => new AnalyticsCountPoint(g.Key.ToString(), g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        // Top 5 services billed
        var topServicesQuery = db.RepairOrderLabor
            .AsNoTracking()
            .Where(l => !l.IsDeleted
                && l.RepairOrder != null
                && !l.RepairOrder.IsDeleted
                && l.RepairOrder.CreatedAt >= fromDate
                && l.RepairOrder.CreatedAt < toExclusive);

        if (branchId.HasValue)
        {
            topServicesQuery = topServicesQuery.Where(l => l.RepairOrder!.BranchId == branchId.Value);
        }

        var topServicesRows = await topServicesQuery
            .Select(l => new { l.Description, l.LineTotal })
            .ToListAsync(cancellationToken);

        var topServices = topServicesRows
            .GroupBy(l => l.Description)
            .Select(g => new AnalyticsPoint(g.Key, g.Sum(x => x.LineTotal ?? 0m)))
            .OrderByDescending(x => x.Value)
            .Take(5)
            .ToList();

        // Top 5 parts billed
        var topPartsQuery = db.RepairOrderParts
            .AsNoTracking()
            .Where(p => !p.IsDeleted
                && p.RepairOrder != null
                && !p.RepairOrder.IsDeleted
                && p.RepairOrder.CreatedAt >= fromDate
                && p.RepairOrder.CreatedAt < toExclusive);

        if (branchId.HasValue)
        {
            topPartsQuery = topPartsQuery.Where(p => p.RepairOrder!.BranchId == branchId.Value);
        }

        var topPartsRows = await topPartsQuery
            .Select(p => new { p.Description, p.LineTotal })
            .ToListAsync(cancellationToken);

        var topParts = topPartsRows
            .GroupBy(p => p.Description)
            .Select(g => new AnalyticsPoint(g.Key, g.Sum(x => x.LineTotal ?? 0m)))
            .OrderByDescending(x => x.Value)
            .Take(5)
            .ToList();

        // Branch comparison (meaningful for Admin)
        var branches = await db.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted)
            .OrderBy(b => b.Name)
            .Select(b => new { b.Id, b.Name })
            .ToListAsync(cancellationToken);

        var branchComparisons = branches
            .Where(b => !branchId.HasValue || b.Id == branchId.Value)
            .Select(b => new AnalyticsBranchComparison(
                b.Name,
                roInvoices.Where(i => i.BranchId == b.Id).Sum(i => i.TotalAmount),
                posInvoices.Where(i => i.BranchId == b.Id).Sum(i => i.TotalAmount),
                repairOrders.Count(r => r.BranchId == b.Id)))
            .ToList();

        var roRevenue = roInvoices.Sum(i => i.TotalAmount);
        var posRevenue = posInvoices.Sum(i => i.TotalAmount);

        return new AnalyticsResult(
            TotalRevenue: roRevenue + posRevenue,
            RepairOrderRevenue: roRevenue,
            PosRevenue: posRevenue,
            TotalRepairOrders: repairOrders.Count,
            CompletedRepairOrders: repairOrders.Count(r => r.Status is (int)RepairOrderStatus.Completed or (int)RepairOrderStatus.Invoiced),
            TotalPosTransactions: posInvoices.Count,
            DailyRepairOrderRevenue: dailyRo,
            DailyPosRevenue: dailyPos,
            RepairOrdersByStatus: roByStatus,
            TopServices: topServices,
            TopParts: topParts,
            BranchComparisons: branchComparisons);
    }
}
