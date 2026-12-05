using System.Globalization;
using System.Text;
using AutoServe.Data;
using AutoServe.Entities.Billing;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Reports;

public enum SalesReportSourceFilter
{
    All = 0,
    RepairOrder = 1,
    PosSale = 2
}

public sealed record SalesReportBranchOption(int Id, string Name, string BranchCode);

public sealed record SalesReportContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanExport,
    IReadOnlyList<SalesReportBranchOption> Branches);

public sealed record SalesReportFilter(
    int? BranchId,
    DateTime? FromDate,
    DateTime? ToDate,
    int Page = 1,
    int PageSize = 15,
    SalesReportSourceFilter Source = SalesReportSourceFilter.All,
    int? PaymentStatus = null);

public sealed record SalesReportSummary(
    decimal Billed,
    decimal Refunds,
    decimal NetBilled,
    decimal GrossCollected,
    decimal NetCollected,
    decimal Receivable,
    decimal RepairOrderSales,
    int RepairOrderCount,
    decimal PosSales,
    int PosCount,
    decimal TotalDiscounts,
    decimal TotalVat,
    int VoidedCount,
    decimal VoidedAmount,
    int RefundCount);

public sealed record SalesReportRevenueMix(
    decimal LaborSubtotal,
    decimal RepairOrderPartsSubtotal,
    decimal PosPartsSubtotal,
    decimal DiscountAmount,
    decimal VatAmount);

public sealed record SalesReportPaymentMethodRow(
    int BranchId,
    string BranchName,
    string BranchCode,
    decimal CashCollected,
    decimal GCashCollected,
    decimal CardCollected,
    decimal Refunds,
    decimal NetCollected);

public sealed record SalesReportBranchRow(
    int BranchId,
    string BranchName,
    string BranchCode,
    int RepairOrderCount,
    decimal RepairOrderSales,
    int PosCount,
    decimal PosSales,
    decimal Billed,
    decimal Refunds,
    decimal NetBilled,
    decimal NetCollected,
    decimal Receivable);

public sealed record SalesReportTransactionRow(
    int Id,
    string ReferenceNo,
    string SourceType,
    string BranchName,
    string BranchCode,
    string CustomerName,
    DateOnly Date,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal Balance,
    string StatusText,
    string Href);

public sealed record SalesReportResult(
    SalesReportSummary Summary,
    SalesReportRevenueMix RevenueMix,
    IReadOnlyList<SalesReportPaymentMethodRow> PaymentMethods,
    IReadOnlyList<SalesReportBranchRow> Branches,
    IReadOnlyList<SalesReportTransactionRow> Transactions,
    int TotalTransactions,
    int Page,
    int PageSize);

public interface ISalesReportService
{
    Task<SalesReportContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SalesReportBranchOption>> GetBranchesAsync(
        CancellationToken cancellationToken = default);

    Task<SalesReportResult> GetReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportCsvAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only sales and receivables report, scoped by branch permissions and aggregated in the database.
/// </summary>
public sealed class SalesReportService : ISalesReportService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public SalesReportService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<SalesReportContext> GetContextAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.ReportsView);

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var canExport = _currentUser.HasPermission(Permissions.ReportsExport);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(b => !b.IsDeleted)
                .OrderBy(b => b.Name)
                .Select(b => new SalesReportBranchOption(b.Id, b.Name, b.BranchCode))
                .ToListAsync(cancellationToken)
            : new List<SalesReportBranchOption>();

        if (canSelectBranch)
        {
            return new SalesReportContext("All branches", "ALL", true, canExport, branches);
        }

        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == branchId && !b.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        return new SalesReportContext(branch.Name, branch.BranchCode, false, canExport, branches);
    }

    public async Task<IReadOnlyList<SalesReportBranchOption>> GetBranchesAsync(
        CancellationToken cancellationToken = default)
    {
        var context = await GetContextAsync(cancellationToken);
        return context.Branches;
    }

    public async Task<SalesReportResult> GetReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _currentUser.EnsurePermission(Permissions.ReportsView);

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var scopedBranchId = ResolveScopedBranchId(filter.BranchId);

        var fromDateOnly = filter.FromDate is DateTime from ? DateOnly.FromDateTime(from) : (DateOnly?)null;
        var toDateOnly = filter.ToDate is DateTime to ? DateOnly.FromDateTime(to) : (DateOnly?)null;
        var paidFromUtc = filter.FromDate is DateTime f
            ? DateTime.SpecifyKind(f.Date, DateTimeKind.Local).ToUniversalTime()
            : (DateTime?)null;
        var paidToUtc = filter.ToDate is DateTime t
            ? DateTime.SpecifyKind(t.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime()
            : (DateTime?)null;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branches = await dbContext.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted)
            .Where(b => scopedBranchId == null || b.Id == scopedBranchId)
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);

        var baseInvoices = dbContext.Invoices
            .AsNoTracking()
            .Where(i => !i.IsDeleted);

        if (scopedBranchId is int branchId)
        {
            baseInvoices = baseInvoices.Where(i => i.BranchId == branchId);
        }

        if (filter.Source == SalesReportSourceFilter.RepairOrder)
        {
            baseInvoices = baseInvoices.Where(i => i.BillingType != InvoicePolicy.BillingTypePosSale);
        }
        else if (filter.Source == SalesReportSourceFilter.PosSale)
        {
            baseInvoices = baseInvoices.Where(i => i.BillingType == InvoicePolicy.BillingTypePosSale);
        }

        // Voided invoices in range (for audit note)
        var voidedInRange = baseInvoices.Where(i => i.PaymentStatus == (int)InvoicePaymentStatus.Voided);
        if (fromDateOnly is DateOnly vf)
        {
            voidedInRange = voidedInRange.Where(i => i.InvoiceDate >= vf);
        }
        if (toDateOnly is DateOnly vt)
        {
            voidedInRange = voidedInRange.Where(i => i.InvoiceDate <= vt);
        }

        var voidedStats = await voidedInRange
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Amount = g.Sum(x => x.TotalAmount) })
            .FirstOrDefaultAsync(cancellationToken);

        // Non-voided invoices in range (for Billed & Revenue Mix)
        var billedInvoices = baseInvoices.Where(i => i.PaymentStatus != (int)InvoicePaymentStatus.Voided);
        if (fromDateOnly is DateOnly bf)
        {
            billedInvoices = billedInvoices.Where(i => i.InvoiceDate >= bf);
        }
        if (toDateOnly is DateOnly bt)
        {
            billedInvoices = billedInvoices.Where(i => i.InvoiceDate <= bt);
        }
        if (filter.PaymentStatus is int billedStatus)
        {
            billedInvoices = billedInvoices.Where(i => i.PaymentStatus == billedStatus);
        }

        var billedByBranchType = await billedInvoices
            .GroupBy(i => new { i.BranchId, IsPos = i.BillingType == InvoicePolicy.BillingTypePosSale })
            .Select(g => new
            {
                g.Key.BranchId,
                g.Key.IsPos,
                Count = g.Count(),
                Total = g.Sum(x => x.TotalAmount),
                Labor = g.Sum(x => x.LaborSubtotal),
                Parts = g.Sum(x => x.PartsSubtotal),
                Discount = g.Sum(x => x.DiscountAmount),
                Vat = g.Sum(x => x.VatAmount)
            })
            .ToListAsync(cancellationToken);

        // Receivables as of range end (sum of balances of Unpaid & PartiallyPaid invoices)
        var receivableInvoices = baseInvoices.Where(i =>
            i.PaymentStatus == (int)InvoicePaymentStatus.Unpaid ||
            i.PaymentStatus == (int)InvoicePaymentStatus.PartiallyPaid);

        if (toDateOnly is DateOnly rt)
        {
            receivableInvoices = receivableInvoices.Where(i => i.InvoiceDate <= rt);
        }

        var receivableByBranch = await receivableInvoices
            .GroupBy(i => i.BranchId)
            .Select(g => new { BranchId = g.Key, Balance = g.Sum(x => x.Balance) })
            .ToDictionaryAsync(x => x.BranchId, x => x.Balance, cancellationToken);

        // Payments in range by PaidAt (gross positive vs negative refunds)
        var paymentsQuery = dbContext.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.Invoice != null && !p.Invoice.IsDeleted);

        if (scopedBranchId is int payBranchId)
        {
            paymentsQuery = paymentsQuery.Where(p => p.Invoice!.BranchId == payBranchId);
        }

        if (filter.Source == SalesReportSourceFilter.RepairOrder)
        {
            paymentsQuery = paymentsQuery.Where(p => p.Invoice!.BillingType != InvoicePolicy.BillingTypePosSale);
        }
        else if (filter.Source == SalesReportSourceFilter.PosSale)
        {
            paymentsQuery = paymentsQuery.Where(p => p.Invoice!.BillingType == InvoicePolicy.BillingTypePosSale);
        }

        if (paidFromUtc is DateTime pf)
        {
            paymentsQuery = paymentsQuery.Where(p => p.PaidAt >= pf);
        }
        if (paidToUtc is DateTime pt)
        {
            paymentsQuery = paymentsQuery.Where(p => p.PaidAt < pt);
        }

        var paymentAggs = await paymentsQuery
            .GroupBy(p => new { p.Invoice!.BranchId, p.PaymentMethod, IsRefund = p.Amount < 0m })
            .Select(g => new
            {
                g.Key.BranchId,
                g.Key.PaymentMethod,
                g.Key.IsRefund,
                Count = g.Count(),
                Amount = g.Sum(x => x.Amount)
            })
            .ToListAsync(cancellationToken);

        var totalBilled = billedByBranchType.Sum(x => x.Total);
        var totalRefunds = Math.Abs(paymentAggs.Where(x => x.IsRefund).Sum(x => x.Amount));
        var refundCount = paymentAggs.Where(x => x.IsRefund).Sum(x => x.Count);
        var grossCollected = paymentAggs.Where(x => !x.IsRefund).Sum(x => x.Amount);
        var netCollected = grossCollected - totalRefunds;

        var roAggs = billedByBranchType.Where(x => !x.IsPos).ToList();
        var posAggs = billedByBranchType.Where(x => x.IsPos).ToList();

        var summary = new SalesReportSummary(
            totalBilled,
            totalRefunds,
            totalBilled - totalRefunds,
            grossCollected,
            netCollected,
            receivableByBranch.Values.Sum(),
            roAggs.Sum(x => x.Total),
            roAggs.Sum(x => x.Count),
            posAggs.Sum(x => x.Total),
            posAggs.Sum(x => x.Count),
            billedByBranchType.Sum(x => x.Discount),
            billedByBranchType.Sum(x => x.Vat),
            voidedStats?.Count ?? 0,
            voidedStats?.Amount ?? 0m,
            refundCount);

        var revenueMix = new SalesReportRevenueMix(
            billedByBranchType.Sum(x => x.Labor),
            roAggs.Sum(x => x.Parts),
            posAggs.Sum(x => x.Parts),
            billedByBranchType.Sum(x => x.Discount),
            billedByBranchType.Sum(x => x.Vat));

        var paymentMethodRows = branches.Select(b =>
        {
            var bPayments = paymentAggs.Where(x => x.BranchId == b.Id).ToList();
            var cash = bPayments.Where(x => !x.IsRefund && x.PaymentMethod == (int)PaymentMethod.Cash).Sum(x => x.Amount);
            var gcash = bPayments.Where(x => !x.IsRefund && x.PaymentMethod == (int)PaymentMethod.GCash).Sum(x => x.Amount);
            var card = bPayments.Where(x => !x.IsRefund && x.PaymentMethod == (int)PaymentMethod.Card).Sum(x => x.Amount);
            var refunds = bPayments.Where(x => x.IsRefund).Sum(x => x.Amount); // negative
            return new SalesReportPaymentMethodRow(
                b.Id,
                b.Name,
                b.BranchCode,
                cash,
                gcash,
                card,
                refunds,
                cash + gcash + card + refunds);
        }).ToList();

        var branchRows = branches.Select(b =>
        {
            var bRo = roAggs.Where(x => x.BranchId == b.Id).ToList();
            var bPos = posAggs.Where(x => x.BranchId == b.Id).ToList();
            var roTotal = bRo.Sum(x => x.Total);
            var posTotal = bPos.Sum(x => x.Total);
            var branchBilled = roTotal + posTotal;
            var branchRefunds = Math.Abs(paymentAggs.Where(x => x.BranchId == b.Id && x.IsRefund).Sum(x => x.Amount));
            var branchCollected = paymentAggs.Where(x => x.BranchId == b.Id).Sum(x => x.Amount);

            return new SalesReportBranchRow(
                b.Id,
                b.Name,
                b.BranchCode,
                bRo.Sum(x => x.Count),
                roTotal,
                bPos.Sum(x => x.Count),
                posTotal,
                branchBilled,
                branchRefunds,
                branchBilled - branchRefunds,
                branchCollected,
                receivableByBranch.GetValueOrDefault(b.Id));
        }).ToList();

        // Paginated invoice rows
        var totalTransactions = await billedInvoices.CountAsync(cancellationToken);

        var pageInvoices = await billedInvoices
            .Include(i => i.Branch)
            .Include(i => i.Customer)
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var transactions = pageInvoices.Select(ToTransactionRow).ToList();

        return new SalesReportResult(
            summary,
            revenueMix,
            paymentMethodRows,
            branchRows,
            transactions,
            totalTransactions,
            page,
            pageSize);
    }

    public async Task<byte[]> ExportCsvAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _currentUser.EnsurePermission(Permissions.ReportsView);
        _currentUser.EnsurePermission(Permissions.ReportsExport);

        var scopedBranchId = ResolveScopedBranchId(filter.BranchId);
        var fromDateOnly = filter.FromDate is DateTime from ? DateOnly.FromDateTime(from) : (DateOnly?)null;
        var toDateOnly = filter.ToDate is DateTime to ? DateOnly.FromDateTime(to) : (DateOnly?)null;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Branch)
            .Include(i => i.Customer)
            .Where(i => !i.IsDeleted && i.PaymentStatus != (int)InvoicePaymentStatus.Voided);

        if (scopedBranchId is int branchId)
        {
            query = query.Where(i => i.BranchId == branchId);
        }

        if (filter.Source == SalesReportSourceFilter.RepairOrder)
        {
            query = query.Where(i => i.BillingType != InvoicePolicy.BillingTypePosSale);
        }
        else if (filter.Source == SalesReportSourceFilter.PosSale)
        {
            query = query.Where(i => i.BillingType == InvoicePolicy.BillingTypePosSale);
        }

        if (fromDateOnly is DateOnly f)
        {
            query = query.Where(i => i.InvoiceDate >= f);
        }

        if (toDateOnly is DateOnly t)
        {
            query = query.Where(i => i.InvoiceDate <= t);
        }

        if (filter.PaymentStatus is int status)
        {
            query = query.Where(i => i.PaymentStatus == status);
        }

        var rows = await query
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.Id)
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine("Date,InvoiceNo,Source,BranchCode,BranchName,Customer,Discount,VAT,Total,AmountPaid,Balance,Status");

        foreach (var inv in rows)
        {
            var isPos = inv.BillingType == InvoicePolicy.BillingTypePosSale;
            var source = isPos ? "POS sale" : "Repair order";
            var customer = inv.Customer?.Name ?? (isPos ? "Walk-in customer" : "Unknown customer");

            csv.Append(inv.InvoiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',');
            csv.Append(Csv(inv.InvoiceNo)).Append(',');
            csv.Append(Csv(source)).Append(',');
            csv.Append(Csv(inv.Branch?.BranchCode ?? string.Empty)).Append(',');
            csv.Append(Csv(inv.Branch?.Name ?? string.Empty)).Append(',');
            csv.Append(Csv(customer)).Append(',');
            csv.Append(inv.DiscountAmount.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            csv.Append(inv.VatAmount.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            csv.Append(inv.TotalAmount.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            csv.Append(inv.AmountPaid.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            csv.Append(inv.Balance.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            csv.AppendLine(Csv(inv.PaymentStatus.ToPaymentStatusText()));
        }

        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private int? ResolveScopedBranchId(int? requestedBranchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return requestedBranchId is > 0 ? requestedBranchId : null;
        }

        return _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");
    }

    private static SalesReportTransactionRow ToTransactionRow(Invoice invoice)
    {
        var isPos = invoice.BillingType == InvoicePolicy.BillingTypePosSale;
        return new SalesReportTransactionRow(
            invoice.Id,
            invoice.InvoiceNo,
            isPos ? "POS sale" : "Repair order",
            invoice.Branch?.Name ?? "Unknown branch",
            invoice.Branch?.BranchCode ?? "—",
            invoice.Customer?.Name ?? (isPos ? "Walk-in customer" : "Unknown customer"),
            invoice.InvoiceDate,
            invoice.DiscountAmount,
            invoice.VatAmount,
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.Balance,
            invoice.PaymentStatus.ToPaymentStatusText(),
            isPos && invoice.PosTransactionId is int posId
                ? $"/pos/transactions/{posId}"
                : $"/invoices/{invoice.Id}");
    }

    private static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
