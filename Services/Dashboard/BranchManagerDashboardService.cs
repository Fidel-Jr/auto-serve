using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Dashboard;

public sealed record BranchManagerTotals(
    decimal BilledAmount,
    decimal CollectedAmount,
    decimal PosCollectedAmount,
    decimal RepairCollectedAmount,
    int OpenRepairOrders,
    int CompletedInRange,
    int WaitingEstimates,
    int UnpaidInvoiceCount,
    decimal OutstandingBalance,
    int OverdueInvoiceCount,
    decimal OverdueBalance,
    int LowStockCount,
    int OutOfStockCount,
    int PendingApprovalsCount,
    int? OldestPendingDays);

public sealed record BranchPendingApprovalRow(
    int Id,
    string RequestTypeText,
    string ReferenceLabel,
    decimal Amount,
    string RequestedByName,
    DateTime CreatedAt);

public sealed record BranchManagerDashboardModel(
    string BranchName,
    string BranchCode,
    DashboardDateRange Range,
    DateTime LastUpdatedAt,
    BranchManagerTotals Totals,
    IReadOnlyList<DashboardTrendPoint> Trend,
    IReadOnlyList<DashboardStageRow> Stages,
    IReadOnlyList<BranchPendingApprovalRow> PendingApprovals,
    IReadOnlyList<DashboardLowStockRow> LowStockItems,
    IReadOnlyList<DashboardAccountRiskRow> AccountsAtRisk);

public interface IBranchManagerDashboardService
{
    Task<BranchManagerDashboardModel> GetBranchAsync(
        DashboardDateRange range = DashboardDateRange.Today,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Branch-scoped operational and financial dashboard for Branch Managers.
/// </summary>
public sealed class BranchManagerDashboardService : IBranchManagerDashboardService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public BranchManagerDashboardService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<BranchManagerDashboardModel> GetBranchAsync(
        DashboardDateRange range = DashboardDateRange.Today,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.DashboardView);

        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("Your account is not assigned to a branch.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .Where(b => b.Id == branchId && !b.IsDeleted)
            .Select(b => new { b.Name, b.BranchCode })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Branch not found.");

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

        // 1. Repair orders (branch-scoped)
        var branchOrders = await dbContext.RepairOrders
            .AsNoTracking()
            .Where(o => !o.IsDeleted && o.BranchId == branchId)
            .Select(o => new { o.Status, o.CompletedAt })
            .ToListAsync(cancellationToken);

        var openOrders = branchOrders.Where(o => o.Status.IsOpen()).ToList();
        var completedInRange = branchOrders.Count(o =>
            o.Status == (int)RepairOrderStatus.Completed &&
            o.CompletedAt >= rangeStartUtc &&
            o.CompletedAt < rangeEndUtc);
        var waitingEstimates = openOrders.Count(o => o.Status == (int)RepairOrderStatus.AwaitingEstimate);

        int StageCount(params RepairOrderStatus[] statuses)
        {
            var codes = statuses.Select(s => (int)s).ToHashSet();
            return openOrders.Count(o => codes.Contains(o.Status));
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

        // 2. Billed, collected, and receivables (branch-scoped)
        var nonVoidedInvoices = await dbContext.Invoices
            .AsNoTracking()
            .Where(inv => !inv.IsDeleted && inv.BranchId == branchId && inv.PaymentStatus != (int)InvoicePaymentStatus.Voided)
            .Select(inv => new
            {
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
            .Where(p => !p.IsDeleted && p.Invoice != null && p.Invoice.BranchId == branchId &&
                        p.PaidAt >= trendStartUtc && p.PaidAt < rangeEndUtc)
            .Select(p => new
            {
                p.Amount,
                p.PaidAt,
                BillingType = p.Invoice!.BillingType
            })
            .ToListAsync(cancellationToken);

        var rangePayments = trendPayments
            .Where(p => p.PaidAt >= rangeStartUtc && p.PaidAt < rangeEndUtc)
            .ToList();

        var grossBilled = nonVoidedInvoices
            .Where(inv => inv.InvoiceDate >= rangeStartDate && inv.InvoiceDate <= todayDate)
            .Sum(inv => inv.TotalAmount);
        var refundsInRange = Math.Abs(rangePayments.Where(p => p.Amount < 0m).Sum(p => p.Amount));
        var netBilled = grossBilled - refundsInRange;

        var netCollected = rangePayments.Sum(p => p.Amount);
        var posCollected = rangePayments
            .Where(p => p.BillingType == Billing.InvoicePolicy.BillingTypePosSale)
            .Sum(p => p.Amount);
        var repairCollected = netCollected - posCollected;

        var openInvoices = nonVoidedInvoices
            .Where(inv => inv.PaymentStatus is (int)InvoicePaymentStatus.Unpaid or (int)InvoicePaymentStatus.PartiallyPaid)
            .ToList();
        var overdueInvoices = openInvoices
            .Where(inv => inv.DueDate is DateOnly due && due < todayDate)
            .ToList();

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

        // 3. Pending approvals (branch-scoped)
        var pendingRaw = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Include(r => r.RequestedByUser)
            .Where(r => r.BranchId == branchId && r.Status == ApprovalRequestStatus.Pending)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.RequestType,
                r.ReferenceId,
                r.Amount,
                RequestedByName = r.RequestedByUser != null ? r.RequestedByUser.FullName : "Staff",
                r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        int? oldestPendingDays = pendingRaw.Count == 0
            ? null
            : (int)Math.Max(0, (DateTime.UtcNow - pendingRaw[0].CreatedAt).TotalDays);

        var pendingApprovals = pendingRaw
            .Take(6)
            .Select(r => new BranchPendingApprovalRow(
                r.Id,
                RequestTypeLabel(r.RequestType),
                $"#{r.ReferenceId}",
                r.Amount,
                r.RequestedByName,
                r.CreatedAt))
            .ToList();

        // 4. Low stock (branch-scoped)
        var lowStockAll = await dbContext.PartStocks
            .AsNoTracking()
            .Where(stock =>
                !stock.IsDeleted &&
                stock.BranchId == branchId &&
                stock.QuantityOnHand <= stock.ReorderLevel &&
                stock.Part != null &&
                stock.Part.Status == PartStatus.Active)
            .Select(stock => new
            {
                PartName = stock.Part!.Name,
                PartNo = stock.Part.PartNo,
                stock.QuantityOnHand,
                stock.ReorderLevel
            })
            .ToListAsync(cancellationToken);

        var lowStockItems = lowStockAll
            .OrderBy(x => x.QuantityOnHand)
            .ThenByDescending(x => x.ReorderLevel - x.QuantityOnHand)
            .Take(6)
            .Select(x => new DashboardLowStockRow(
                x.PartName,
                x.PartNo,
                branch.BranchCode,
                x.QuantityOnHand,
                x.ReorderLevel))
            .ToList();

        // 5. Company accounts at risk in this branch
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
            .Where(c => balancesByCustomer.ContainsKey(c.Id))
            .Select(c =>
            {
                var info = balancesByCustomer[c.Id];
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

        var totals = new BranchManagerTotals(
            BilledAmount: netBilled,
            CollectedAmount: netCollected,
            PosCollectedAmount: posCollected,
            RepairCollectedAmount: repairCollected,
            OpenRepairOrders: openOrders.Count,
            CompletedInRange: completedInRange,
            WaitingEstimates: waitingEstimates,
            UnpaidInvoiceCount: openInvoices.Count,
            OutstandingBalance: openInvoices.Sum(x => x.Balance),
            OverdueInvoiceCount: overdueInvoices.Count,
            OverdueBalance: overdueInvoices.Sum(x => x.Balance),
            LowStockCount: lowStockAll.Count,
            OutOfStockCount: lowStockAll.Count(x => x.QuantityOnHand <= 0),
            PendingApprovalsCount: pendingRaw.Count,
            OldestPendingDays: oldestPendingDays);

        return new BranchManagerDashboardModel(
            branch.Name,
            branch.BranchCode,
            range,
            DateTime.UtcNow,
            totals,
            trend,
            stages,
            pendingApprovals,
            lowStockItems,
            accountsAtRisk);
    }

    private static string RequestTypeLabel(int requestType) => requestType switch
    {
        ApprovalRequestTypes.EstimateDiscount => "Estimate discount",
        ApprovalRequestTypes.StockAdjustment => "Stock adjustment",
        ApprovalRequestTypes.PurchaseOrder => "Purchase order",
        ApprovalRequestTypes.POSDiscount => "POS discount",
        ApprovalRequestTypes.VoidInvoice => "Invoice void",
        ApprovalRequestTypes.Refund => "Refund",
        _ => "Request"
    };
}
