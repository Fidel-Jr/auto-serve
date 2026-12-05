using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Dashboard;

public enum DashboardDateRange
{
    Today = 0,
    ThisWeek = 1,
    ThisMonth = 2
}

public sealed record CompanyTotals(
    int BranchCount,
    decimal BilledAmount,
    decimal CollectedAmount,
    int OpenRepairOrders,
    int CompletedInRange,
    int WaitingEstimates,
    int UnpaidInvoiceCount,
    decimal OutstandingBalance,
    int OverdueInvoiceCount,
    decimal OverdueBalance,
    int LowStockCount,
    int WaitingForManagers,
    int? OldestWaitingDays,
    int SelfApprovedThisWeek);

public sealed record CompanyBranchCard(
    int BranchId,
    string Name,
    string BranchCode,
    int OpenRepairOrders,
    int AwaitingPartsCount,
    int UnpaidInvoiceCount,
    decimal OutstandingBalance,
    int LowStockCount,
    int WaitingForManagers,
    bool IsActive,
    decimal CollectedAmount = 0m,
    decimal BilledAmount = 0m);

public sealed record DashboardTrendPoint(
    string Label,
    decimal Billed,
    decimal Collected);

public sealed record DashboardStageRow(
    string Label,
    int Count,
    bool IsBottleneck);

public sealed record DashboardAccountRiskRow(
    int CustomerId,
    string Name,
    string CustomerNo,
    decimal Balance,
    decimal OverdueAmount,
    decimal? CreditLimit);

public sealed record DashboardLowStockRow(
    string PartName,
    string PartNo,
    string BranchCode,
    int QuantityOnHand,
    int ReorderLevel);

public sealed record DashboardExceptionRow(
    string RequestTypeText,
    string BranchCode,
    string ReferenceLabel,
    decimal Amount,
    string StatusText,
    bool IsSelfApproved,
    DateTime CreatedAt);

public sealed record CompanyDashboard(
    DashboardDateRange Range,
    DateTime LastUpdatedAt,
    CompanyTotals Totals,
    IReadOnlyList<DashboardTrendPoint> Trend,
    IReadOnlyList<DashboardStageRow> Stages,
    IReadOnlyList<CompanyBranchCard> Branches,
    IReadOnlyList<DashboardAccountRiskRow> AccountsAtRisk,
    IReadOnlyList<DashboardLowStockRow> LowStockItems,
    IReadOnlyList<DashboardExceptionRow> RecentExceptions);

public interface IAdminDashboardService
{
    Task<CompanyDashboard> GetCompanyAsync(
        DashboardDateRange range = DashboardDateRange.Today,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only company-wide dashboard for Owner / Admin. It aggregates every
/// branch and never exposes a transactional action.
/// </summary>
public sealed class AdminDashboardService : IAdminDashboardService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public AdminDashboardService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<CompanyDashboard> GetCompanyAsync(
        DashboardDateRange range = DashboardDateRange.Today,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.DashboardView);
        _currentUser.EnsurePermission(Permissions.BranchesViewAll);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var nowLocal = DateTime.Now;
        var todayLocal = nowLocal.Date;
        var rangeStartLocal = range switch
        {
            DashboardDateRange.ThisWeek => todayLocal.AddDays(-(((int)todayLocal.DayOfWeek + 6) % 7)),
            DashboardDateRange.ThisMonth => new DateTime(todayLocal.Year, todayLocal.Month, 1),
            _ => todayLocal
        };

        var rangeStartDate = DateOnly.FromDateTime(rangeStartLocal);
        var todayDate = DateOnly.FromDateTime(todayLocal);
        var rangeStartUtc = DateTime.SpecifyKind(rangeStartLocal, DateTimeKind.Local).ToUniversalTime();
        var rangeEndUtc = DateTime.SpecifyKind(todayLocal.AddDays(1), DateTimeKind.Local).ToUniversalTime();

        var trendStartLocal = range == DashboardDateRange.Today
            ? todayLocal.AddDays(-6)
            : rangeStartLocal;
        var trendStartDate = DateOnly.FromDateTime(trendStartLocal);
        var trendStartUtc = DateTime.SpecifyKind(trendStartLocal, DateTimeKind.Local).ToUniversalTime();

        var branches = await dbContext.Branches
            .AsNoTracking()
            .Where(branch => !branch.IsDeleted)
            .OrderBy(branch => branch.Name)
            .Select(branch => new
            {
                branch.Id,
                branch.Name,
                branch.BranchCode,
                branch.Status
            })
            .ToListAsync(cancellationToken);

        // 1. Repair orders (open stages + completed in range)
        var allOrders = await dbContext.RepairOrders
            .AsNoTracking()
            .Where(order => !order.IsDeleted)
            .Select(order => new
            {
                order.BranchId,
                order.Status,
                order.CompletedAt
            })
            .ToListAsync(cancellationToken);

        var openOrdersList = allOrders.Where(o => o.Status.IsOpen()).ToList();
        var openByBranch = openOrdersList
            .GroupBy(o => o.BranchId)
            .ToDictionary(g => g.Key, g => g.Count());
        var awaitingPartsByBranch = openOrdersList
            .Where(o => o.Status == (int)RepairOrderStatus.AwaitingParts)
            .GroupBy(o => o.BranchId)
            .ToDictionary(g => g.Key, g => g.Count());
        var completedInRange = allOrders.Count(o =>
            o.Status == (int)RepairOrderStatus.Completed &&
            o.CompletedAt >= rangeStartUtc &&
            o.CompletedAt < rangeEndUtc);
        var waitingEstimates = openOrdersList.Count(o => o.Status == (int)RepairOrderStatus.AwaitingEstimate);

        int StageCount(params RepairOrderStatus[] statuses)
        {
            var codes = statuses.Select(s => (int)s).ToHashSet();
            return openOrdersList.Count(o => codes.Contains(o.Status));
        }

        var stages = new List<DashboardStageRow>
        {
            new("Pending Inspection", StageCount(RepairOrderStatus.PendingInspection, RepairOrderStatus.Diagnosing), false),
            new("Awaiting Estimate", StageCount(RepairOrderStatus.AwaitingEstimate), false),
            new("Estimate Sent", StageCount(RepairOrderStatus.EstimateSent), false),
            new("On Hold", StageCount(RepairOrderStatus.OnHold), false),
            new("Approved", StageCount(RepairOrderStatus.Approved), false),
            new("Awaiting Parts", StageCount(RepairOrderStatus.AwaitingParts), true),
            new("In Progress", StageCount(RepairOrderStatus.InProgress), false)
        };

        // 2. Billed (non-voided invoices minus refunds) & Outstanding receivables
        var nonVoidedInvoices = await dbContext.Invoices
            .AsNoTracking()
            .Where(inv => !inv.IsDeleted && inv.PaymentStatus != (int)InvoicePaymentStatus.Voided)
            .Select(inv => new
            {
                inv.BranchId,
                inv.CustomerId,
                inv.InvoiceDate,
                inv.DueDate,
                inv.TotalAmount,
                inv.Balance,
                inv.PaymentStatus
            })
            .ToListAsync(cancellationToken);

        var trendPayments = await dbContext.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.PaidAt >= trendStartUtc && p.PaidAt < rangeEndUtc)
            .Select(p => new
            {
                BranchId = p.Invoice!.BranchId,
                p.Amount,
                p.PaidAt
            })
            .ToListAsync(cancellationToken);

        var rangePayments = trendPayments
            .Where(p => p.PaidAt >= rangeStartUtc && p.PaidAt < rangeEndUtc)
            .ToList();

        var billedByBranch = nonVoidedInvoices
            .Where(inv => inv.InvoiceDate >= rangeStartDate && inv.InvoiceDate <= todayDate)
            .GroupBy(inv => inv.BranchId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.TotalAmount));

        var refundsByBranch = rangePayments
            .Where(p => p.Amount < 0m)
            .GroupBy(p => p.BranchId)
            .ToDictionary(g => g.Key, g => Math.Abs(g.Sum(x => x.Amount)));

        var collectedByBranch = rangePayments
            .GroupBy(p => p.BranchId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var openInvoices = nonVoidedInvoices
            .Where(inv => inv.PaymentStatus is (int)InvoicePaymentStatus.Unpaid or (int)InvoicePaymentStatus.PartiallyPaid)
            .ToList();

        var unpaidByBranch = openInvoices
            .GroupBy(inv => inv.BranchId)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Balance: g.Sum(x => x.Balance)));

        var overdueInvoices = openInvoices
            .Where(inv => inv.DueDate is DateOnly due && due < todayDate)
            .ToList();

        // Trend points
        var trendDays = Enumerable.Range(0, (todayLocal - trendStartLocal).Days + 1)
            .Select(offset => trendStartLocal.AddDays(offset))
            .ToList();

        var billedByDay = nonVoidedInvoices
            .Where(inv => inv.InvoiceDate >= trendStartDate && inv.InvoiceDate <= todayDate)
            .GroupBy(inv => inv.InvoiceDate)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.TotalAmount));

        var refundByDay = trendPayments
            .Where(p => p.Amount < 0m)
            .GroupBy(p => DateOnly.FromDateTime(p.PaidAt.ToLocalTime()))
            .ToDictionary(g => g.Key, g => Math.Abs(g.Sum(x => x.Amount)));

        var collectedByDay = trendPayments
            .GroupBy(p => DateOnly.FromDateTime(p.PaidAt.ToLocalTime()))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var trend = trendDays.Select(day =>
        {
            var key = DateOnly.FromDateTime(day);
            var billed = billedByDay.GetValueOrDefault(key) - refundByDay.GetValueOrDefault(key);
            var collected = collectedByDay.GetValueOrDefault(key);
            return new DashboardTrendPoint(day.ToString("MMM d"), billed, collected);
        }).ToList();

        // 3. Low stock
        var lowStockAll = await dbContext.PartStocks
            .AsNoTracking()
            .Where(stock =>
                !stock.IsDeleted &&
                stock.QuantityOnHand <= stock.ReorderLevel &&
                stock.Part != null &&
                stock.Part.Status == PartStatus.Active)
            .Select(stock => new
            {
                stock.BranchId,
                BranchCode = stock.Branch != null ? stock.Branch.BranchCode : "—",
                PartName = stock.Part!.Name,
                PartNo = stock.Part.PartNo,
                stock.QuantityOnHand,
                stock.ReorderLevel
            })
            .ToListAsync(cancellationToken);

        var lowStockByBranch = lowStockAll
            .GroupBy(x => x.BranchId)
            .ToDictionary(g => g.Key, g => g.Count());

        var topLowStock = lowStockAll
            .OrderBy(x => x.QuantityOnHand)
            .ThenByDescending(x => x.ReorderLevel - x.QuantityOnHand)
            .Take(5)
            .Select(x => new DashboardLowStockRow(
                x.PartName,
                x.PartNo,
                x.BranchCode,
                x.QuantityOnHand,
                x.ReorderLevel))
            .ToList();

        // 4. Waiting for managers + Self-approved this week + Recent exceptions
        var pendingApprovals = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(r => r.Status == ApprovalRequestStatus.Pending)
            .Select(r => new { r.BranchId, r.CreatedAt })
            .ToListAsync(cancellationToken);

        var waitingByBranch = pendingApprovals
            .GroupBy(r => r.BranchId)
            .ToDictionary(g => g.Key, g => g.Count());

        int? oldestWaitingDays = pendingApprovals.Count == 0
            ? null
            : (int)Math.Max(0, (DateTime.UtcNow - pendingApprovals.Min(r => r.CreatedAt)).TotalDays);

        var weekStartLocal = todayLocal.AddDays(-(((int)todayLocal.DayOfWeek + 6) % 7));
        var weekStartUtc = DateTime.SpecifyKind(weekStartLocal, DateTimeKind.Local).ToUniversalTime();

        var selfApprovedThisWeek = await dbContext.ApprovalRequests
            .AsNoTracking()
            .CountAsync(r =>
                r.IsSelfApproved &&
                r.DecidedAt >= weekStartUtc &&
                r.DecidedAt < rangeEndUtc,
                cancellationToken);

        var recentExceptionsRaw = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Include(r => r.Branch)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(5)
            .Select(r => new
            {
                r.RequestType,
                BranchCode = r.Branch != null ? r.Branch.BranchCode : "—",
                r.ReferenceId,
                r.Amount,
                r.Status,
                r.IsSelfApproved,
                r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var recentExceptions = recentExceptionsRaw.Select(r => new DashboardExceptionRow(
            RequestTypeLabel(r.RequestType),
            r.BranchCode,
            $"#{r.ReferenceId}",
            r.Amount,
            StatusLabel(r.Status),
            r.IsSelfApproved,
            r.CreatedAt)).ToList();

        // 5. Company accounts at risk (overdue or >= 80% of credit limit)
        var activeCompanyAccounts = await dbContext.Customers
            .AsNoTracking()
            .Where(c => !c.IsDeleted && c.AllowAccount && c.Status == CustomerStatus.Active)
            .Select(c => new { c.Id, c.Name, c.CustomerNo, c.CreditLimit })
            .ToListAsync(cancellationToken);

        var balancesByCustomer = openInvoices
            .Where(inv => inv.CustomerId.HasValue)
            .GroupBy(inv => inv.CustomerId!.Value)
            .ToDictionary(
                g => g.Key,
                g => (
                    Balance: g.Sum(x => x.Balance),
                    Overdue: g.Where(x => x.DueDate is DateOnly d && d < todayDate).Sum(x => x.Balance)));

        var accountsAtRisk = activeCompanyAccounts
            .Select(c =>
            {
                balancesByCustomer.TryGetValue(c.Id, out var info);
                return new DashboardAccountRiskRow(
                    c.Id,
                    c.Name,
                    c.CustomerNo,
                    info.Balance,
                    info.Overdue,
                    c.CreditLimit);
            })
            .Where(a => a.OverdueAmount > 0m || (a.CreditLimit is > 0m && a.Balance >= a.CreditLimit.Value * 0.8m))
            .OrderByDescending(a => a.OverdueAmount)
            .ThenByDescending(a => a.Balance)
            .Take(5)
            .ToList();

        // 6. Branch cards sorted by revenue (Billed desc, then Collected desc, then Name)
        var cards = branches.Select(branch =>
        {
            unpaidByBranch.TryGetValue(branch.Id, out var invInfo);
            var billed = billedByBranch.GetValueOrDefault(branch.Id) - refundsByBranch.GetValueOrDefault(branch.Id);
            var collected = collectedByBranch.GetValueOrDefault(branch.Id);

            return new CompanyBranchCard(
                branch.Id,
                branch.Name,
                branch.BranchCode,
                openByBranch.GetValueOrDefault(branch.Id),
                awaitingPartsByBranch.GetValueOrDefault(branch.Id),
                invInfo.Count,
                invInfo.Balance,
                lowStockByBranch.GetValueOrDefault(branch.Id),
                waitingByBranch.GetValueOrDefault(branch.Id),
                branch.Status == BranchStatus.Active,
                collected,
                billed);
        })
        .OrderByDescending(c => c.BilledAmount)
        .ThenByDescending(c => c.CollectedAmount)
        .ThenBy(c => c.Name)
        .ToList();

        var totalBilled = cards.Sum(c => c.BilledAmount);
        var totalCollected = cards.Sum(c => c.CollectedAmount);

        var totals = new CompanyTotals(
            cards.Count,
            totalBilled,
            totalCollected,
            openOrdersList.Count,
            completedInRange,
            waitingEstimates,
            openInvoices.Count,
            openInvoices.Sum(x => x.Balance),
            overdueInvoices.Count,
            overdueInvoices.Sum(x => x.Balance),
            lowStockAll.Count,
            pendingApprovals.Count,
            oldestWaitingDays,
            selfApprovedThisWeek);

        return new CompanyDashboard(
            range,
            DateTime.UtcNow,
            totals,
            trend,
            stages,
            cards,
            accountsAtRisk,
            topLowStock,
            recentExceptions);
    }

    private static string RequestTypeLabel(int requestType) => requestType switch
    {
        ApprovalRequestTypes.EstimateDiscount => "Estimate discount",
        ApprovalRequestTypes.StockAdjustment => "Stock adjustment",
        ApprovalRequestTypes.PurchaseOrder => "Purchase order",
        ApprovalRequestTypes.POSDiscount => "POS discount",
        ApprovalRequestTypes.VoidInvoice => "Invoice void",
        ApprovalRequestTypes.Refund => "Refund",
        _ => "Exception"
    };

    private static string StatusLabel(int status) => status switch
    {
        ApprovalRequestStatus.Approved => "Approved",
        ApprovalRequestStatus.Rejected => "Rejected",
        _ => "Waiting"
    };
}
