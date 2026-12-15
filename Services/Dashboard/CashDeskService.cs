using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.PointOfSale;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Dashboard;

public sealed record CashDeskCollected(
    decimal Total,
    int Count,
    decimal Cash,
    decimal GCash,
    decimal Card);

public sealed record CashDeskReadyRow(
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    bool IsCompany,
    string VehicleDescription,
    DateTime? CompletedAt);

public sealed record CashDeskWaitingRow(
    int InvoiceId,
    string InvoiceNo,
    string CustomerName,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal Balance);

public sealed record CashDeskCompanyRow(
    int InvoiceId,
    int CustomerId,
    string CompanyName,
    string InvoiceNo,
    decimal Balance,
    DateOnly? DueDate,
    bool IsOverdue,
    int OverdueDays);

public sealed record CashDeskRequestRow(
    int RequestId,
    string Type,
    string Reference,
    DateTime CreatedAt,
    string Status);

public sealed record CashDeskPaymentRow(
    int PaymentId,
    string DocumentNo,
    DateTime PaidAt,
    string CustomerOrItems,
    int PaymentMethod,
    string PaymentMethodText,
    decimal Amount,
    string ReceiptHref);

public sealed record CashDeskDashboard(
    string BranchName,
    string BranchCode,
    CashDeskCollected Collected,
    decimal OverdueBalance,
    int OverdueCount,
    IReadOnlyList<CashDeskReadyRow> ReadyOrders,
    int ReadyCount,
    IReadOnlyList<CashDeskWaitingRow> WaitingInvoices,
    decimal WaitingBalance,
    int WaitingCount,
    IReadOnlyList<CashDeskCompanyRow> CompanyFollowUps,
    IReadOnlyList<CashDeskRequestRow> MyRequests,
    IReadOnlyList<CashDeskPaymentRow> TodayPayments);

public interface ICashDeskService
{
    Task<CashDeskDashboard> GetCashDeskAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);
}

public sealed class CashDeskService : ICashDeskService
{
    private const int ReadyLimit = 10;
    private const int WaitingLimit = 10;
    private const int CompanyLimit = 10;
    private const int RequestLimit = 10;
    private const int PaymentLimit = 25;
    private const int CompanyFollowUpDays = 14;

    private static readonly string[] AllowedRoles =
    {
        RoleNames.Cashier,
        RoleNames.BranchManager
    };

    private static readonly int[] OpenInvoiceStatuses =
    {
        (int)InvoicePaymentStatus.Unpaid,
        (int)InvoicePaymentStatus.PartiallyPaid
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public CashDeskService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<CashDeskDashboard> GetCashDeskAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        EnsureCashDesk();

        var branchId = RequireBranchId();
        var userId = RequireUserId();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = fromDate ?? today;
        var end = toDate ?? today;
        if (end < start)
        {
            (start, end) = (end, start);
        }
        var todayUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var tomorrowUtc = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var collected = await GetCollectedAsync(dbContext, branchId, todayUtc, tomorrowUtc, cancellationToken);
        var overdue = await GetOverdueAsync(dbContext, branchId, today, cancellationToken);
        var (readyRows, readyCount) = await GetReadyAsync(dbContext, branchId, cancellationToken);
        var (waitingRows, waitingBalance, waitingCount) =
            await GetWaitingAsync(dbContext, branchId, cancellationToken);
        var companyRows = await GetCompanyFollowUpsAsync(dbContext, branchId, today, cancellationToken);
        var requestRows = await GetMyRequestsAsync(dbContext, branchId, userId, cancellationToken);
        var paymentRows = await GetTodayPaymentsAsync(
            dbContext, branchId, todayUtc, tomorrowUtc, cancellationToken);

        return new CashDeskDashboard(
            branch.Name,
            branch.BranchCode,
            collected,
            overdue.Balance,
            overdue.Count,
            readyRows,
            readyCount,
            waitingRows,
            waitingBalance,
            waitingCount,
            companyRows,
            requestRows,
            paymentRows);
    }

    private static async Task<CashDeskCollected> GetCollectedAsync(
        AppDbContext dbContext,
        int branchId,
        DateTime todayUtc,
        DateTime tomorrowUtc,
        CancellationToken cancellationToken)
    {
        var payments = BuildTodayPaymentsQuery(dbContext, branchId, todayUtc, tomorrowUtc);

        var total = await payments.SumAsync(payment => payment.Amount, cancellationToken);
        var count = await payments.CountAsync(cancellationToken);

        var byMethod = await payments
            .GroupBy(payment => payment.PaymentMethod)
            .Select(group => new { Method = group.Key, Total = group.Sum(item => item.Amount) })
            .ToListAsync(cancellationToken);

        decimal MethodTotal(int method) =>
            byMethod.FirstOrDefault(row => row.Method == method)?.Total ?? 0m;

        return new CashDeskCollected(
            total,
            count,
            MethodTotal((int)PaymentMethod.Cash),
            MethodTotal((int)PaymentMethod.GCash),
            MethodTotal((int)PaymentMethod.Card));
    }

    private static async Task<(decimal Balance, int Count)> GetOverdueAsync(
        AppDbContext dbContext,
        int branchId,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Invoices
            .AsNoTracking()
            .Where(invoice =>
                invoice.BranchId == branchId &&
                OpenInvoiceStatuses.Contains(invoice.PaymentStatus) &&
                invoice.DueDate != null &&
                invoice.DueDate < today);

        var balance = await query.SumAsync(invoice => invoice.Balance, cancellationToken);
        var count = await query.CountAsync(cancellationToken);

        return (balance, count);
    }

    private static async Task<(IReadOnlyList<CashDeskReadyRow> Rows, int Count)> GetReadyAsync(
        AppDbContext dbContext,
        int branchId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.RepairOrders
            .AsNoTracking()
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .Where(order =>
                order.BranchId == branchId &&
                order.Status == (int)RepairOrderStatus.Completed &&
                !dbContext.Invoices.Any(invoice => invoice.RepairOrderId == order.Id));

        var count = await query.CountAsync(cancellationToken);

        var orders = await query
            .OrderByDescending(order => order.CompletedAt)
            .ThenByDescending(order => order.Id)
            .Take(ReadyLimit)
            .ToListAsync(cancellationToken);

        var rows = orders
            .Select(order => new CashDeskReadyRow(
                order.Id,
                order.RoNumber,
                order.Customer?.Name ?? "Unknown customer",
                order.Customer?.CustomerType == AutoServe.Entities.Customer.CustomerType.Company,
                BuildVehicleDescription(
                    order.Vehicle?.Make,
                    order.Vehicle?.Model,
                    order.Vehicle?.ModelYear),
                order.CompletedAt))
            .ToList();

        return (rows, count);
    }

    private static async Task<(IReadOnlyList<CashDeskWaitingRow> Rows, decimal Balance, int Count)>
        GetWaitingAsync(
            AppDbContext dbContext,
            int branchId,
            CancellationToken cancellationToken)
    {
        var query = dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Customer)
            .Where(invoice =>
                invoice.BranchId == branchId &&
                OpenInvoiceStatuses.Contains(invoice.PaymentStatus) &&
                (invoice.DueDate == null || invoice.DueDate <= invoice.InvoiceDate) &&
                invoice.Balance > 0m);

        var balance = await query.SumAsync(invoice => invoice.Balance, cancellationToken);
        var count = await query.CountAsync(cancellationToken);

        var invoices = await query
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Id)
            .Take(WaitingLimit)
            .ToListAsync(cancellationToken);

        var rows = invoices
            .Select(invoice => new CashDeskWaitingRow(
                invoice.Id,
                invoice.InvoiceNo,
                invoice.Customer?.Name ?? "Unknown customer",
                invoice.TotalAmount,
                invoice.AmountPaid,
                invoice.Balance))
            .ToList();

        return (rows, balance, count);
    }

    private static async Task<IReadOnlyList<CashDeskCompanyRow>> GetCompanyFollowUpsAsync(
        AppDbContext dbContext,
        int branchId,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var horizon = today.AddDays(CompanyFollowUpDays);

        var invoices = await dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Customer)
            .Where(invoice =>
                invoice.BranchId == branchId &&
                OpenInvoiceStatuses.Contains(invoice.PaymentStatus) &&
                invoice.DueDate != null &&
                invoice.DueDate <= horizon &&
                invoice.Balance > 0m)
            .OrderBy(invoice => invoice.DueDate)
            .ThenByDescending(invoice => invoice.Id)
            .Take(CompanyLimit)
            .ToListAsync(cancellationToken);

        return invoices
            .Select(invoice =>
            {
                var due = invoice.DueDate!.Value;
                var overdueDays = Math.Max(0, today.DayNumber - due.DayNumber);

                return new CashDeskCompanyRow(
                    invoice.Id,
                    invoice.CustomerId ?? 0,
                    invoice.Customer?.Name ?? "Unknown company",
                    invoice.InvoiceNo,
                    invoice.Balance,
                    invoice.DueDate,
                    due < today,
                    overdueDays);
            })
            .ToList();
    }

    private static async Task<IReadOnlyList<CashDeskRequestRow>> GetMyRequestsAsync(
        AppDbContext dbContext,
        int branchId,
        int userId,
        CancellationToken cancellationToken)
    {
        var requests = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Where(request =>
                request.BranchId == branchId &&
                request.RequestedBy == userId &&
                request.Status == ApprovalRequestStatus.Pending &&
                (request.RequestType == ApprovalRequestTypes.VoidInvoice ||
                 request.RequestType == ApprovalRequestTypes.Refund ||
                 request.RequestType == ApprovalRequestTypes.POSDiscount))
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(RequestLimit)
            .ToListAsync(cancellationToken);

        if (requests.Count == 0)
        {
            return Array.Empty<CashDeskRequestRow>();
        }

        var invoiceIds = requests
            .Where(request => request.ReferenceType == ApprovalReferenceTypes.Invoice)
            .Select(request => request.ReferenceId)
            .Distinct()
            .ToList();

        var invoiceNumbers = invoiceIds.Count == 0
            ? new Dictionary<int, string>()
            : await dbContext.Invoices
                .AsNoTracking()
                .Where(invoice => invoiceIds.Contains(invoice.Id))
                .ToDictionaryAsync(invoice => invoice.Id, invoice => invoice.InvoiceNo, cancellationToken);

        return requests
            .Select(request =>
            {
                var (type, reference) = request.RequestType switch
                {
                    ApprovalRequestTypes.VoidInvoice => (
                        "Void invoice",
                        invoiceNumbers.TryGetValue(request.ReferenceId, out var voidInvoice)
                            ? voidInvoice
                            : $"Invoice #{request.ReferenceId}"),
                    ApprovalRequestTypes.Refund => (
                        "Refund",
                        invoiceNumbers.TryGetValue(request.ReferenceId, out var refundInvoice)
                            ? refundInvoice
                            : $"Invoice #{request.ReferenceId}"),
                    _ => ("POS discount", $"Request #{request.Id}")
                };

                return new CashDeskRequestRow(
                    request.Id,
                    type,
                    reference,
                    request.CreatedAt,
                    "Waiting");
            })
            .ToList();
    }

    private static async Task<IReadOnlyList<CashDeskPaymentRow>> GetTodayPaymentsAsync(
        AppDbContext dbContext,
        int branchId,
        DateTime todayUtc,
        DateTime tomorrowUtc,
        CancellationToken cancellationToken)
    {
        var payments = await BuildTodayPaymentsQuery(dbContext, branchId, todayUtc, tomorrowUtc)
            .Include(payment => payment.Invoice)!
                .ThenInclude(invoice => invoice!.Customer)
            .OrderByDescending(payment => payment.PaidAt)
            .ThenByDescending(payment => payment.Id)
            .Take(PaymentLimit)
            .ToListAsync(cancellationToken);

        if (payments.Count == 0)
        {
            return Array.Empty<CashDeskPaymentRow>();
        }

        var posTransactionIds = payments
            .Where(payment => payment.Invoice?.PosTransactionId is int)
            .Select(payment => payment.Invoice!.PosTransactionId!.Value)
            .Distinct()
            .ToList();

        var posItems = posTransactionIds.Count == 0
            ? new List<PosTransactionItem>()
            : await dbContext.PosTransactionItems
                .AsNoTracking()
                .Include(item => item.Part)
                .Where(item => posTransactionIds.Contains(item.PosTransactionId) && !item.IsDeleted)
                .ToListAsync(cancellationToken);

        var summaryByPos = posItems
            .GroupBy(item => item.PosTransactionId)
            .ToDictionary(
                group => group.Key,
                group => string.Join(
                    ", ",
                    group.Select(item =>
                        $"{item.Part?.PartNo ?? $"#{item.PartId}"} x{item.Quantity}")));

        return payments
            .Select(payment =>
            {
                var invoice = payment.Invoice;
                string customerOrItems;

                if (invoice?.PosTransactionId is int posId)
                {
                    customerOrItems = summaryByPos.TryGetValue(posId, out var summary) && summary.Length > 0
                        ? summary
                        : invoice.Customer?.Name ?? "POS sale";
                }
                else
                {
                    customerOrItems = invoice?.Customer?.Name ?? "Unknown customer";
                }

                return new CashDeskPaymentRow(
                    payment.Id,
                    payment.PaymentNo,
                    payment.PaidAt,
                    customerOrItems,
                    payment.PaymentMethod,
                    payment.PaymentMethod.ToPaymentMethodText(),
                    payment.Amount,
                    $"/receipts/{payment.Id}");
            })
            .ToList();
    }

    private static IQueryable<Payment> BuildTodayPaymentsQuery(
        AppDbContext dbContext,
        int branchId,
        DateTime todayUtc,
        DateTime tomorrowUtc) =>
        dbContext.Payments
            .AsNoTracking()
            .Where(payment =>
                payment.Status == PaymentPolicy.PostedStatus &&
                payment.PaidAt >= todayUtc &&
                payment.PaidAt < tomorrowUtc &&
                payment.Invoice!.BranchId == branchId &&
                payment.Invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided);

    private static string BuildVehicleDescription(string? make, string? model, int? modelYear)
    {
        var description = string.Join(
            " ",
            new[] { make, model }.Where(value => !string.IsNullOrWhiteSpace(value)));

        return modelYear is int year && year > 0
            ? $"{description}, {year}"
            : description;
    }

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureCashDesk()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !AllowedRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "The cash desk is only available to the Cashier and the Branch Manager.");
        }

        _currentUser.EnsurePermission(Permissions.CashDeskView);
    }
}