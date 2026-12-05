using System.Data;
using Microsoft.EntityFrameworkCore;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.RepairOrders;
using Permissions = AutoServe.Services.Auth.Permissions;
using InvoiceEntity = AutoServe.Entities.Billing.Invoice;

namespace AutoServe.Services.Billing;

public static class InvoicePolicy
{
    public const decimal VatRate = EstimatePolicy.VatRate;
    public const int CompanyAccountDueDays = 15;
    public const int BillingTypeRepairOrder = 1;
    public const int BillingTypePosSale = 3;

    public const string LaborItemType = "Labor";
    public const string PartsItemType = "Parts";
}

public sealed record InvoiceBranchOption(
    int Id,
    string Name,
    string BranchCode,
    bool IsCurrent);

public sealed record InvoiceListContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanCreate,
    IReadOnlyList<InvoiceBranchOption> Branches);

public sealed record InvoiceStats(
    decimal UnpaidBalance,
    int UnpaidCount,
    decimal OverdueBalance,
    int OverdueCount,
    decimal PaidThisWeek,
    int ReadyToInvoice,
    IReadOnlyDictionary<int, int> StatusCounts);

public sealed record InvoiceListFilter(
    int? BranchId,
    int? PaymentStatus,
    string? Search,
    int Page,
    int PageSize);

public sealed record InvoiceListRow(
    int Id,
    string InvoiceNo,
    DateOnly InvoiceDate,
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    string CustomerNo,
    bool IsCompany,
    string VehiclePlate,
    DateOnly? DueDate,
    decimal TotalAmount,
    decimal Balance,
    int PaymentStatus,
    string PaymentStatusText,
    bool IsOverdue);

public sealed record InvoiceListPage(
    IReadOnlyList<InvoiceListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record ReadyToInvoiceRow(
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    bool IsCompany,
    string VehicleDescription,
    DateTime? CompletedAt);

public sealed record InvoiceItemRow(
    int Id,
    string ItemType,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record InvoicePaymentRow(
    int Id,
    string PaymentNo,
    DateTime PaidAt,
    decimal Amount,
    int PaymentMethod,
    string PaymentMethodText,
    string ReceivedByName,
    string? ReferenceNumber);

public sealed record InvoiceDetailView(
    int Id,
    string InvoiceNo,
    string BranchName,
    string BranchCode,
    string CustomerName,
    string CustomerNo,
    bool IsCompany,
    string CustomerContactNumber,
    string VehiclePlate,
    string VehicleDescription,
    int RepairOrderId,
    string RoNumber,
    string? EstimateNo,
    DateTime? RepairOrderCompletedAt,
    DateOnly InvoiceDate,
    DateOnly? DueDate,
    string CreatedByName,
    DateTime CreatedAt,
    int PaymentStatus,
    string PaymentStatusText,
    bool IsOverdue,
    decimal LaborSubtotal,
    decimal PartsSubtotal,
    decimal DiscountAmount,
    string? DiscountReason,
    decimal NetAmount,
    decimal VatRate,
    decimal VatAmount,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal Balance,
    IReadOnlyList<InvoiceItemRow> LaborItems,
    IReadOnlyList<InvoiceItemRow> PartItems,
    IReadOnlyList<InvoicePaymentRow> Payments,
    bool CanRecordPayment);

public interface IInvoiceService
{
    Task<InvoiceListContext> GetListContextAsync(CancellationToken cancellationToken = default);

    Task<InvoiceStats> GetStatsAsync(int? branchId, CancellationToken cancellationToken = default);

    Task<InvoiceListPage> GetPageAsync(
        InvoiceListFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReadyToInvoiceRow>> GetReadyToInvoiceAsync(
        int? branchId,
        CancellationToken cancellationToken = default);

    Task<int> CreateFromRepairOrderAsync(
        int repairOrderId,
        bool overrideCreditLimit = false,
        CancellationToken cancellationToken = default);

    Task<InvoiceDetailView?> GetDetailAsync(
        int invoiceId,
        CancellationToken cancellationToken = default);
}

public sealed class InvoiceService : IInvoiceService
{
    private static readonly string[] CreatorRoles =
    {
        RoleNames.Cashier,
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IDocumentNumberService _documentNumbers;

    public InvoiceService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IDocumentNumberService documentNumbers)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _documentNumbers = documentNumbers;
    }

    public async Task<InvoiceListContext> GetListContextAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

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
                .Select(candidate => new InvoiceBranchOption(
                    candidate.Id,
                    candidate.Name,
                    candidate.BranchCode,
                    candidate.Id == branchId))
                .ToListAsync(cancellationToken)
            : new List<InvoiceBranchOption>
            {
                new(branch.Id, branch.Name, branch.BranchCode, true)
            };

        return new InvoiceListContext(
            canSelectBranch ? "All branches" : branch.Name,
            canSelectBranch ? "ALL" : branch.BranchCode,
            canSelectBranch,
            IsCreator(),
            branches);
    }

    public async Task<InvoiceStats> GetStatsAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var (scopedBranchId, _) = ResolveBranchScope(branchId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var weekStart = DateTime.UtcNow.Date.AddDays(-(((int)DateTime.UtcNow.DayOfWeek + 6) % 7));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Invoices.AsNoTracking().AsQueryable();

        if (scopedBranchId is int id)
        {
            query = query.Where(invoice => invoice.BranchId == id);
        }

        var openStatuses = new[]
        {
            (int)InvoicePaymentStatus.Unpaid,
            (int)InvoicePaymentStatus.PartiallyPaid
        };

        var unpaidInvoices = await query
            .Where(invoice => openStatuses.Contains(invoice.PaymentStatus))
            .Select(invoice => invoice.Balance)
            .ToListAsync(cancellationToken);

        var unpaidBalance = unpaidInvoices.Sum();
        var unpaidCount = unpaidInvoices.Count;

        var overdueQuery = query.Where(invoice =>
            openStatuses.Contains(invoice.PaymentStatus) &&
            invoice.DueDate != null &&
            invoice.DueDate < today);

        var overdueBalances = await overdueQuery
            .Select(invoice => invoice.Balance)
            .ToListAsync(cancellationToken);

        var overdueBalance = overdueBalances.Sum();
        var overdueCount = overdueBalances.Count;

        var payments = dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.PaidAt >= weekStart);

        if (scopedBranchId is int paymentBranchId)
        {
            payments = payments.Where(payment => payment.Invoice!.BranchId == paymentBranchId);
        }

        var paidThisWeek = (await payments
            .Select(payment => payment.Amount)
            .ToListAsync(cancellationToken)).Sum();

        var readyToInvoiceQuery = dbContext.RepairOrders
            .AsNoTracking()
            .Where(order =>
                order.Status == (int)RepairOrderStatus.Completed &&
                !dbContext.Invoices.Any(invoice => invoice.RepairOrderId == order.Id));

        if (scopedBranchId is int readyBranchId)
        {
            readyToInvoiceQuery = readyToInvoiceQuery.Where(order => order.BranchId == readyBranchId);
        }

        var readyToInvoice = await readyToInvoiceQuery.CountAsync(cancellationToken);

        var statusCounts = (await query
                .GroupBy(invoice => invoice.PaymentStatus)
                .Select(group => new { Status = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => row.Status, row => row.Count);

        statusCounts[0] = statusCounts.Values.Sum();

        return new InvoiceStats(
            unpaidBalance,
            unpaidCount,
            overdueBalance,
            overdueCount,
            paidThisWeek,
            readyToInvoice,
            statusCounts);
    }

    public async Task<InvoiceListPage> GetPageAsync(
        InvoiceListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var (branchId, _) = ResolveBranchScope(filter.BranchId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Branch)
            .Include(invoice => invoice.Customer)
            .Include(invoice => invoice.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .AsQueryable();

        if (branchId is int scopedBranchId)
        {
            query = query.Where(invoice => invoice.BranchId == scopedBranchId);
        }

        query = query.Where(invoice => invoice.BillingType != InvoicePolicy.BillingTypePosSale);

        if (filter.PaymentStatus is int status)
        {
            if (status == -1)
            {
                var openStatuses = new[]
                {
                    (int)InvoicePaymentStatus.Unpaid,
                    (int)InvoicePaymentStatus.PartiallyPaid
                };
                query = query.Where(invoice => openStatuses.Contains(invoice.PaymentStatus));
            }
            else
            {
                query = query.Where(invoice => invoice.PaymentStatus == status);
            }
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(invoice =>
                EF.Functions.Like(invoice.InvoiceNo, pattern) ||
                EF.Functions.Like(invoice.Customer!.Name, pattern) ||
                EF.Functions.Like(invoice.RepairOrder!.RoNumber, pattern) ||
                EF.Functions.Like(invoice.RepairOrder!.Vehicle!.PlateNumber, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var invoices = await query
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = invoices
            .Select(invoice => new InvoiceListRow(
                invoice.Id,
                invoice.InvoiceNo,
                invoice.InvoiceDate,
                invoice.RepairOrderId ?? 0,
                invoice.RepairOrder?.RoNumber ?? "—",
                invoice.Customer?.Name ?? "Unknown customer",
                invoice.Customer?.CustomerNo ?? "—",
                invoice.Customer?.CustomerType == CustomerType.Company,
                invoice.RepairOrder?.Vehicle?.PlateNumber ?? "—",
                invoice.DueDate,
                invoice.TotalAmount,
                invoice.Balance,
                invoice.PaymentStatus,
                invoice.PaymentStatus.ToPaymentStatusText(),
                invoice.DueDate is DateOnly due &&
                    due < today &&
                    invoice.PaymentStatus is (int)InvoicePaymentStatus.Unpaid
                        or (int)InvoicePaymentStatus.PartiallyPaid))
            .ToList();

        return new InvoiceListPage(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<ReadyToInvoiceRow>> GetReadyToInvoiceAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var (scopedBranchId, _) = ResolveBranchScope(branchId);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.RepairOrders
            .AsNoTracking()
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .Where(order =>
                order.Status == (int)RepairOrderStatus.Completed &&
                !dbContext.Invoices.Any(invoice => invoice.RepairOrderId == order.Id));

        if (scopedBranchId is int id)
        {
            query = query.Where(order => order.BranchId == id);
        }

        var orders = await query
            .OrderByDescending(order => order.CompletedAt)
            .ThenByDescending(order => order.Id)
            .Take(10)
            .ToListAsync(cancellationToken);

        return orders
            .Select(order => new ReadyToInvoiceRow(
                order.Id,
                order.RoNumber,
                order.Customer?.Name ?? "Unknown customer",
                order.Customer?.CustomerType == CustomerType.Company,
                BuildVehicleDescription(order.Vehicle?.Make, order.Vehicle?.Model, order.Vehicle?.ModelYear),
                order.CompletedAt))
            .ToList();
    }

    public Task<int> CreateFromRepairOrderAsync(
        int repairOrderId,
        bool overrideCreditLimit = false,
        CancellationToken cancellationToken = default)
    {
        EnsureCreator();

        return _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(repairOrderId, overrideCreditLimit, cancellationToken),
            cancellationToken);
    }

    private async Task<int> CreateOnceAsync(
        int repairOrderId,
        bool overrideCreditLimit,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();
        var userId = RequireUserId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .Include(order => order.Customer)
            .FirstOrDefaultAsync(
                order => order.Id == repairOrderId && order.BranchId == branchId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                "The repair order was not found in your branch.");

        if (repairOrder.Status != (int)RepairOrderStatus.Completed)
        {
            throw new InvalidOperationException(
                "Only a completed repair order can be invoiced.");
        }

        var alreadyInvoiced = await dbContext.Invoices
            .AnyAsync(invoice => invoice.RepairOrderId == repairOrder.Id, cancellationToken);

        if (alreadyInvoiced)
        {
            throw new InvalidOperationException(
                "This repair order has already been invoiced.");
        }

        var estimate = await dbContext.Estimates
            .AsNoTracking()
            .Where(candidate => candidate.RepairOrderId == repairOrder.Id)
            .OrderByDescending(candidate => candidate.VersionNo)
            .ThenByDescending(candidate => candidate.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "The approved estimate for this repair order could not be found.");

        var laborLines = await dbContext.RepairOrderLabor
            .AsNoTracking()
            .Include(line => line.Service)
            .Where(line =>
                line.EstimateId == estimate.Id &&
                line.RepairOrderId == repairOrder.Id &&
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(line => line.Part)
            .Where(line =>
                line.EstimateId == estimate.Id &&
                line.RepairOrderId == repairOrder.Id &&
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved)
            .OrderBy(line => line.Id)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var invoiceDate = DateOnly.FromDateTime(now);

        var customer = repairOrder.Customer;
        var isOnAccount = customer?.AllowAccount == true;
        var dueDate = isOnAccount
            ? invoiceDate.AddDays(customer.PaymentTermsDays > 0 ? customer.PaymentTermsDays : InvoicePolicy.CompanyAccountDueDays)
            : (DateOnly?)null;

        // Create invoice object with Items collection
        var invoice = new InvoiceEntity
        {
            BranchId = branchId,
            InvoiceNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Invoice, branchId, cancellationToken),
            RepairOrderId = repairOrder.Id,
            CustomerId = repairOrder.CustomerId,
            IssuedBy = userId,
            InvoiceDate = invoiceDate,
            DueDate = dueDate,
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            VatRate = InvoicePolicy.VatRate,
            DiscountAmount = estimate.DiscountAmount,
            DiscountReason = estimate.DiscountReason,
            PaymentStatus = (int)InvoicePaymentStatus.Unpaid,
            AmountPaid = 0m,
            CreatedAt = now,
            UpdatedAt = now,
            Items = new List<InvoiceItem>()
        };

        // Calculate subtotals first
        var laborSubtotal = 0m;
        var partsSubtotal = 0m;

        foreach (var line in laborLines)
        {
            var rate = line.LaborRate
                ?? line.Service?.LaborRate
                ?? (line.LineTotal is decimal approvedTotal && line.EstimatedHours > 0
                    ? approvedTotal / line.EstimatedHours
                    : (decimal?)null);

            if (rate is null or < 0)
            {
                throw new InvalidOperationException(
                    $"The approved labor rate for {line.Description} is missing.");
            }

            var quantity = line.EstimatedHours;
            var lineTotal = Round(quantity * rate.Value);

            if (lineTotal <= 0)
            {
                continue;
            }

            laborSubtotal += lineTotal;

            invoice.Items.Add(new InvoiceItem
            {
                ItemType = InvoicePolicy.LaborItemType,
                RepairOrderLaborId = line.Id,
                Description = line.Description,
                Quantity = quantity,
                UnitPrice = rate.Value,
                LineTotal = lineTotal,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        foreach (var line in partLines)
        {
            var quantity = line.QuantityUsed;

            if (quantity <= 0)
            {
                continue;
            }

            var price = line.UnitPrice
                ?? line.Part?.SellingPrice
                ?? 0m;

            if (price < 0)
            {
                throw new InvalidOperationException(
                    $"The approved unit price for {line.Description} is missing.");
            }

            var lineTotal = Round(quantity * price);

            partsSubtotal += lineTotal;

            invoice.Items.Add(new InvoiceItem
            {
                ItemType = InvoicePolicy.PartsItemType,
                RepairOrderPartId = line.Id,
                Description = line.Description,
                Quantity = quantity,
                UnitPrice = price,
                LineTotal = lineTotal,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        if (invoice.Items.Count == 0)
        {
            throw new InvalidOperationException(
                "This repair order has no approved lines to invoice.");
        }

        var subtotal = laborSubtotal + partsSubtotal;
        var discount = Math.Min(Math.Max(0m, estimate.DiscountAmount), subtotal);
        var net = subtotal - discount;
        var vatAmount = Round(net * InvoicePolicy.VatRate / 100m);
        var total = net + vatAmount;

        invoice.LaborSubtotal = laborSubtotal;
        invoice.PartsSubtotal = partsSubtotal;
        invoice.DiscountAmount = discount;
        invoice.VatAmount = vatAmount;
        invoice.TotalAmount = total;
        invoice.Balance = total;

        // Check credit limit for on-account invoices
        decimal? overriddenCurrentBalance = null;
        if (isOnAccount && customer!.CreditLimit.HasValue)
        {
            var currentBalance = await GetOnAccountBalanceAsync(dbContext, customer.Id, cancellationToken);
            var projectedBalance = currentBalance + total;

            if (projectedBalance > customer.CreditLimit.Value)
            {
                if (!overrideCreditLimit)
                {
                    throw new InvalidOperationException(
                        $"This invoice would exceed the customer's credit limit of {Peso(customer.CreditLimit.Value)}. " +
                        $"Current balance: {Peso(currentBalance)}, Invoice total: {Peso(total)}, " +
                        $"Projected balance: {Peso(projectedBalance)}. " +
                        "A Branch Manager must approve to override the credit limit.");
                }

                if (!_currentUser.HasPermission(Permissions.CompanyAccountsManage))
                {
                    throw new UnauthorizedAccessException(
                        "Only a Branch Manager or Administrator can override a credit limit.");
                }

                overriddenCurrentBalance = currentBalance;
            }
        }

        // Persist the invoice before adding its line items. This gives each line a
        // concrete InvoiceId and avoids relying on graph ordering when SQL Server
        // validates the invoice-item foreign key constraints.
        var invoiceItems = invoice.Items.ToArray();
        invoice.Items.Clear();
        dbContext.Invoices.Add(invoice);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            throw new InvalidOperationException(
                "Failed to save invoice. " + (ex.InnerException?.Message ?? ex.Message), ex);
        }

        foreach (var item in invoiceItems)
        {
            item.InvoiceId = invoice.Id;
        }

        dbContext.InvoiceItems.AddRange(invoiceItems);

        repairOrder.Status = (int)RepairOrderStatus.Invoiced;
        repairOrder.UpdatedAt = now;

        dbContext.RepairOrderStatusHistory.Add(new RepairOrderStatusHistory
        {
            RepairOrderId = repairOrder.Id,
            FromStatus = (int)RepairOrderStatus.Completed,
            ToStatus = (int)RepairOrderStatus.Invoiced,
            ChangedBy = userId,
            Remarks = $"Invoice {invoice.InvoiceNo} created.",
            CreatedAt = now
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            throw new InvalidOperationException(
                "Failed to update repair order status. " + (ex.InnerException?.Message ?? ex.Message), ex);
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "InvoiceCreated",
            TableName = "Invoices",
            RecordId = invoice.Id,
            RecordLabel = invoice.InvoiceNo,
            Description = $"Invoice {invoice.InvoiceNo} created from {repairOrder.RoNumber}.",
            NewValues = $"{{\"RepairOrderId\":{repairOrder.Id},\"TotalAmount\":{total}}}",
            CreatedAt = now
        });

        if (overriddenCurrentBalance is decimal prevBalance && customer is not null && customer.CreditLimit.HasValue)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                BranchId = branchId,
                UserId = userId,
                Action = "CreditLimitOverride",
                TableName = "Invoices",
                RecordId = invoice.Id,
                RecordLabel = invoice.InvoiceNo,
                Description = $"Overrode credit limit of {Peso(customer.CreditLimit.Value)} for {customer.Name} ({customer.CustomerNo}) on {invoice.InvoiceNo}. Prior balance: {Peso(prevBalance)}, invoice total: {Peso(total)}.",
                CreatedAt = now
            });
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            throw new InvalidOperationException(
                "Failed to write audit log. " + (ex.InnerException?.Message ?? ex.Message), ex);
        }

        await transaction.CommitAsync(cancellationToken);

        return invoice.Id;
    }

    public async Task<InvoiceDetailView?> GetDetailAsync(
        int invoiceId,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Include(candidate => candidate.Branch)
            .Include(candidate => candidate.Customer)
            .Include(candidate => candidate.IssuedByUser)
            .Include(candidate => candidate.Items)
            .Include(candidate => candidate.Payments)
                .ThenInclude(payment => payment.ReceivedByUser)
            .Include(candidate => candidate.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId, cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        if (!CanViewBranch(invoice.BranchId))
        {
            throw new UnauthorizedAccessException(
                "You can only view invoices for your branch.");
        }

        var estimateNumber = invoice.RepairOrderId <= 0
            ? null
            : await dbContext.Estimates
                .AsNoTracking()
                .Where(estimate => estimate.RepairOrderId == invoice.RepairOrderId)
                .OrderByDescending(estimate => estimate.VersionNo)
                .ThenByDescending(estimate => estimate.Id)
                .Select(estimate => estimate.EstimateNo)
                .FirstOrDefaultAsync(cancellationToken);

        var items = invoice.Items
            .OrderBy(item => item.Id)
            .Select(item => new InvoiceItemRow(
                item.Id,
                item.ItemType,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.LineTotal))
            .ToList();

        var payments = invoice.Payments
            .OrderBy(payment => payment.PaidAt)
            .ThenBy(payment => payment.Id)
            .Select(payment => new InvoicePaymentRow(
                payment.Id,
                payment.PaymentNo,
                payment.PaidAt,
                payment.Amount,
                payment.PaymentMethod,
                payment.PaymentMethod.ToPaymentMethodText(),
                payment.ReceivedByUser?.FullName ?? "System",
                payment.ReferenceNumber))
            .ToList();

        var vehicle = invoice.RepairOrder?.Vehicle;
        var net = invoice.LaborSubtotal + invoice.PartsSubtotal - invoice.DiscountAmount;

        return new InvoiceDetailView(
            invoice.Id,
            invoice.InvoiceNo,
            invoice.Branch?.Name ?? "Unknown branch",
            invoice.Branch?.BranchCode ?? string.Empty,
            invoice.Customer?.Name ?? "Unknown customer",
            invoice.Customer?.CustomerNo ?? "—",
            invoice.Customer?.CustomerType == CustomerType.Company,
            invoice.Customer?.ContactNumber ?? string.Empty,
            vehicle?.PlateNumber ?? "—",
            BuildVehicleDescription(vehicle?.Make, vehicle?.Model, vehicle?.ModelYear),
            invoice.RepairOrderId ?? 0,
            invoice.RepairOrder?.RoNumber ?? "—",
            estimateNumber,
            invoice.RepairOrder?.CompletedAt,
            invoice.InvoiceDate,
            invoice.DueDate,
            invoice.IssuedByUser?.FullName ?? "Unknown user",
            invoice.CreatedAt,
            invoice.PaymentStatus,
            invoice.PaymentStatus.ToPaymentStatusText(),
            invoice.DueDate is DateOnly due &&
                due < today &&
                invoice.PaymentStatus is (int)InvoicePaymentStatus.Unpaid
                    or (int)InvoicePaymentStatus.PartiallyPaid,
            invoice.LaborSubtotal,
            invoice.PartsSubtotal,
            invoice.DiscountAmount,
            invoice.DiscountReason,
            net,
            invoice.VatRate,
            invoice.VatAmount,
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.Balance,
            items.Where(item => item.ItemType == InvoicePolicy.LaborItemType).ToList(),
            items.Where(item => item.ItemType == InvoicePolicy.PartsItemType).ToList(),
            payments,
            IsCreator());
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

    private bool CanViewBranch(int branchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return true;
        }

        return RequireBranchId() == branchId;
    }

    private static string BuildVehicleDescription(string? make, string? model, int? modelYear)
    {
        var description = string.Join(
            " ",
            new[] { make, model }.Where(value => !string.IsNullOrWhiteSpace(value)));

        return modelYear is int year && year > 0
            ? $"{description}, {year}"
            : description;
    }

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureViewer() =>
        _currentUser.EnsurePermission(Permissions.BillingView);

    private void EnsureCreator()
    {
        if (!IsCreator())
        {
            throw new UnauthorizedAccessException(
                "Only a Cashier or a Branch Manager can create invoices.");
        }

        _currentUser.EnsurePermission(Permissions.BillingInvoice);
    }

    private bool IsCreator()
    {
        var roleName = _currentUser.RoleName;

        return !string.IsNullOrWhiteSpace(roleName) &&
            CreatorRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<decimal> GetOnAccountBalanceAsync(
        AppDbContext dbContext,
        int customerId,
        CancellationToken cancellationToken)
    {
        // Sum of unpaid balances across all branches for on-account invoices.
        return await dbContext.Invoices
            .AsNoTracking()
            .Where(i => !i.IsDeleted
                && i.CustomerId == customerId
                && i.DueDate.HasValue
                && (i.PaymentStatus == (int)InvoicePaymentStatus.Unpaid
                    || i.PaymentStatus == (int)InvoicePaymentStatus.PartiallyPaid))
            .SumAsync(i => i.Balance, cancellationToken);
    }
}
