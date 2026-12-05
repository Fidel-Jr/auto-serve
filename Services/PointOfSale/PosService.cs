using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Part;
using AutoServe.Entities.PointOfSale;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.PointOfSale;

public sealed class PosService : IPosService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly IStockService _stockService;

    public PosService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IDocumentNumberService documentNumbers,
        IStockService stockService)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _documentNumbers = documentNumbers;
        _stockService = stockService;
    }

    public async Task<PosSaleContext> GetSaleContextAsync(CancellationToken cancellationToken = default)
    {
        EnsureCashier();
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId && !candidate.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var balancesByCustomer = await dbContext.Invoices
            .AsNoTracking()
            .Where(i => !i.IsDeleted
                && i.CustomerId.HasValue
                && i.DueDate.HasValue
                && (i.PaymentStatus == (int)InvoicePaymentStatus.Unpaid
                    || i.PaymentStatus == (int)InvoicePaymentStatus.PartiallyPaid))
            .GroupBy(i => i.CustomerId!.Value)
            .Select(g => new { CustomerId = g.Key, Balance = g.Sum(i => i.Balance) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.Balance, cancellationToken);

        var accountCustomers = (await dbContext.Customers
            .AsNoTracking()
            .Where(c => !c.IsDeleted && c.AllowAccount && c.Status == CustomerStatus.Active)
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.CustomerNo,
                c.Name,
                c.CreditLimit,
                c.PaymentTermsDays
            })
            .ToListAsync(cancellationToken))
            .Select(c => new PosAccountCustomerOption(
                c.Id,
                c.CustomerNo,
                c.Name,
                c.CreditLimit,
                c.PaymentTermsDays,
                balancesByCustomer.GetValueOrDefault(c.Id)))
            .ToList();

        return new PosSaleContext(branch.Name, branch.BranchCode, accountCustomers);
    }

    public async Task<PosTransactionContext> GetTransactionContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var scopedBranchId = canSelectBranch
            ? (branchId is > 0 ? branchId : null)
            : RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(candidate => !candidate.IsDeleted)
                .OrderBy(candidate => candidate.Name)
                .Select(candidate => new PosBranchOption(candidate.Id, candidate.Name, candidate.BranchCode))
                .ToListAsync(cancellationToken)
            : new List<PosBranchOption>();

        var selectedBranch = scopedBranchId is int id
            ? await dbContext.Branches
                .AsNoTracking()
                .FirstOrDefaultAsync(candidate => candidate.Id == id && !candidate.IsDeleted, cancellationToken)
            : null;

        if (!canSelectBranch && selectedBranch is null)
        {
            throw new InvalidOperationException("Your branch could not be found.");
        }

        return new PosTransactionContext(
            selectedBranch?.Name ?? (canSelectBranch ? "All branches" : "—"),
            selectedBranch?.BranchCode ?? (canSelectBranch ? "ALL" : "—"),
            canSelectBranch,
            _currentUser.HasPermission(Permissions.PosSale),
            branches);
    }

    public async Task<IReadOnlyList<PosPartRow>> SearchPartsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        EnsureCashier();
        var branchId = RequireBranchId();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var term = search?.Trim();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Parts
            .AsNoTracking()
            .Where(part => !part.IsDeleted && part.Status == PartStatus.Active
                && dbContext.PartStocks.Any(stock =>
                    stock.PartId == part.Id && stock.BranchId == branchId && !stock.IsDeleted))
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(part =>
                EF.Functions.Like(part.PartNo, pattern) ||
                EF.Functions.Like(part.Name, pattern) ||
                EF.Functions.Like(part.Brand, pattern));
        }

        var parts = await query
            .Select(part => new
            {
                Part = part,
                QuantitySold = dbContext.PosTransactionItems
                    .Where(item =>
                        item.PartId == part.Id &&
                        !item.IsDeleted &&
                        dbContext.PosTransactions.Any(transaction =>
                            transaction.Id == item.PosTransactionId &&
                            transaction.BranchId == branchId &&
                            !transaction.IsDeleted))
                    .Sum(item => (int?)item.Quantity) ?? 0
            })
            .OrderByDescending(row => row.QuantitySold)
            .ThenBy(row => row.Part.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var partIds = parts.Select(row => row.Part.Id).ToList();
        var stocks = partIds.Count == 0
            ? new Dictionary<int, PartStock>()
            : await dbContext.PartStocks
                .AsNoTracking()
                .Where(stock => partIds.Contains(stock.PartId) && stock.BranchId == branchId && !stock.IsDeleted)
                .ToDictionaryAsync(stock => stock.PartId, cancellationToken);

        return parts.Select(row =>
        {
            var part = row.Part;
            var onHand = stocks.TryGetValue(part.Id, out var stock) ? stock.QuantityOnHand : 0;
            return new PosPartRow(
                part.Id,
                part.PartNo,
                part.Name,
                part.Brand,
                part.Unit,
                part.SellingPrice,
                onHand,
                stock?.ReorderLevel ?? 0);
        }).ToList();
    }

    public async Task<int?> RequestDiscountApprovalAsync(
        decimal discountAmount,
        string reason,
        CancellationToken cancellationToken = default)
    {
        EnsureCashier();
        var branchId = RequireBranchId();
        var userId = RequireUserId();
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (discountAmount <= 0)
        {
            throw new InvalidOperationException("The discount amount must be greater than zero.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await dbContext.ApprovalRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(request =>
                request.BranchId == branchId &&
                request.RequestedBy == userId &&
                request.RequestType == ApprovalRequestTypes.POSDiscount &&
                request.Status == ApprovalRequestStatus.Pending &&
                request.ReferenceId == 0 &&
                request.Amount == discountAmount,
                cancellationToken);

        if (existing is not null)
        {
            return existing.Id;
        }

        var approval = new ApprovalRequest
        {
            BranchId = branchId,
            RequestType = ApprovalRequestTypes.POSDiscount,
            ReferenceType = ApprovalReferenceTypes.PosTransaction,
            ReferenceId = 0,
            PartId = null,
            MovementType = null,
            QuantityChange = null,
            Amount = discountAmount,
            Reason = trimmedReason,
            RequestedBy = userId,
            Status = ApprovalRequestStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        dbContext.ApprovalRequests.Add(approval);
        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "PosDiscountRequested",
            TableName = "ApprovalRequests",
            RecordId = approval.Id,
            RecordLabel = $"#{approval.Id}",
            Description = $"POS discount request #{approval.Id} for {Round(discountAmount)}.",
            NewValues = $"{{\"Amount\":{discountAmount}}}",
            CreatedAt = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return approval.Id;
    }

    public async Task<PosSaleResult> CompleteSaleAsync(
        CreatePosSaleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureCashier();
        var branchId = RequireBranchId();
        var userId = RequireUserId();
        var now = DateTime.UtcNow;

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new InvalidOperationException("Add at least one item to the sale.");
        }

        if (request.Lines.Any(line => line.Quantity <= 0))
        {
            throw new InvalidOperationException("Every item quantity must be greater than zero.");
        }

        var paymentMethod = ValidatePaymentMethod(request.PaymentMethod);
        var referenceNumber = NormalizeReference(request.ReferenceNumber);

        if ((PaymentMethod)paymentMethod is not (PaymentMethod.Cash or PaymentMethod.OnAccount) && referenceNumber is null)
        {
            throw new InvalidOperationException(
                $"A reference number is required for {((PaymentMethod)paymentMethod).ToMethodText()} payments.");
        }

        var partIds = request.Lines.Select(line => line.PartId).Distinct().ToList();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var parts = await dbContext.Parts
            .AsNoTracking()
            .Where(part => partIds.Contains(part.Id) && !part.IsDeleted)
            .ToDictionaryAsync(part => part.Id, cancellationToken);

        var missingParts = partIds.Where(id => !parts.ContainsKey(id)).ToList();
        if (missingParts.Count > 0)
        {
            throw new InvalidOperationException($"Part #{string.Join(", ", missingParts)} could not be found.");
        }

        var stocks = await dbContext.PartStocks
            .AsNoTracking()
            .Where(stock => partIds.Contains(stock.PartId) && stock.BranchId == branchId && !stock.IsDeleted)
            .ToDictionaryAsync(stock => stock.PartId, cancellationToken);

        var subtotal = Round(request.Lines.Sum(line =>
        {
            var part = parts[line.PartId];
            var unitPrice = line.UnitPrice ?? part.SellingPrice;
            return Round(line.Quantity * unitPrice);
        }));

        var groupedLines = request.Lines
            .GroupBy(line => line.PartId)
            .Select(group => new
            {
                PartId = group.Key,
                Quantity = group.Sum(line => line.Quantity),
                UnitPrice = group.First().UnitPrice
            })
            .ToList();

        foreach (var group in groupedLines)
        {
            var available = stocks.TryGetValue(group.PartId, out var stock) ? stock.QuantityOnHand : 0;
            if (group.Quantity > available)
            {
                throw new InvalidOperationException(
                    $"Insufficient stock for {parts[group.PartId].PartNo} at this branch " +
                    $"(quantity on hand: {available}).");
            }
        }

        var discountAmount = Round(request.DiscountAmount);
        if (discountAmount < 0 || discountAmount > subtotal)
        {
            throw new InvalidOperationException("The discount amount must be between zero and the subtotal.");
        }

        var vatRate = PosPolicy.VatRate;
        var vatAmount = Round((subtotal - discountAmount) * vatRate / 100m);
        var totalAmount = subtotal - discountAmount + vatAmount;

        var discountThreshold = Round(subtotal * PosPolicy.DiscountApprovalPercent / 100m);
        int? approvalRequestId = request.ApprovalRequestId;
        ApprovalRequest? discountApproval = null;

        if (discountAmount > discountThreshold)
        {
            if (approvalRequestId is null)
            {
                throw new InvalidOperationException(
                    $"A discount above {PosPolicy.DiscountApprovalPercent:0.##}% of the subtotal needs " +
                    "Branch Manager approval. Request discount approval first.");
            }

            discountApproval = await dbContext.ApprovalRequests
                .Include(approval => approval.DecidedByUser)
                    .ThenInclude(user => user!.Role)
                .FirstOrDefaultAsync(approval =>
                    approval.Id == approvalRequestId.Value &&
                    approval.BranchId == branchId &&
                    approval.RequestType == ApprovalRequestTypes.POSDiscount &&
                    approval.Status == ApprovalRequestStatus.Approved &&
                    approval.Amount >= discountAmount &&
                    approval.ReferenceId == 0,
                    cancellationToken);

            if (discountApproval is null ||
                discountApproval.DecidedByUser?.Role?.Name != RoleNames.BranchManager)
            {
                throw new InvalidOperationException(
                    "The discount was not approved by the Branch Manager.");
            }
        }

        var isOnAccount = paymentMethod == (int)PaymentMethod.OnAccount;
        Customer? accountCustomer = null;
        decimal? overriddenCurrentBalance = null;

        if (isOnAccount)
        {
            if (request.CustomerId is not int customerId)
            {
                throw new InvalidOperationException("Select a company account for On Account sales.");
            }

            accountCustomer = await dbContext.Customers
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == customerId && !c.IsDeleted && c.Status == CustomerStatus.Active, cancellationToken)
                ?? throw new InvalidOperationException("The selected company account could not be found.");

            if (!accountCustomer.AllowAccount)
            {
                throw new InvalidOperationException("The selected customer is not enabled for On Account billing.");
            }

            if (accountCustomer.CreditLimit.HasValue)
            {
                var currentBalance = await dbContext.Invoices
                    .AsNoTracking()
                    .Where(i => !i.IsDeleted
                        && i.CustomerId == accountCustomer.Id
                        && i.DueDate.HasValue
                        && (i.PaymentStatus == (int)InvoicePaymentStatus.Unpaid
                            || i.PaymentStatus == (int)InvoicePaymentStatus.PartiallyPaid))
                    .SumAsync(i => i.Balance, cancellationToken);

                var projectedBalance = currentBalance + totalAmount;
                if (projectedBalance > accountCustomer.CreditLimit.Value)
                {
                    if (!request.OverrideCreditLimit)
                    {
                        throw new InvalidOperationException(
                            $"This sale would exceed {accountCustomer.Name}'s credit limit of \u20B1{accountCustomer.CreditLimit.Value:N2}. " +
                            $"Current balance: \u20B1{currentBalance:N2}, Sale total: \u20B1{totalAmount:N2}, " +
                            $"Projected balance: \u20B1{projectedBalance:N2}. " +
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
        }

        decimal amountTendered;
        decimal change;

        if (paymentMethod == (int)PaymentMethod.Cash)
        {
            if (request.AmountTendered is not decimal tendered)
            {
                throw new InvalidOperationException("The amount tendered is required for cash payments.");
            }

            amountTendered = Round(tendered);

            if (amountTendered < totalAmount)
            {
                throw new InvalidOperationException(
                    "The amount tendered cannot be less than the total amount.");
            }

            change = Round(amountTendered - totalAmount);
        }
        else if (isOnAccount)
        {
            amountTendered = 0m;
            change = 0m;
        }
        else
        {
            amountTendered = totalAmount;
            change = 0m;
        }

        var posNumber = await _documentNumbers.NextAsync(
            dbContext, DocumentTypes.PosTransaction, branchId, cancellationToken);

        var posTransaction = new PosTransaction
        {
            BranchId = branchId,
            PosNumber = posNumber,
            CustomerId = request.CustomerId,
            CashierId = userId,
            Subtotal = subtotal,
            DiscountAmount = discountAmount,
            VatRate = vatRate,
            VatAmount = vatAmount,
            TotalAmount = totalAmount,
            PaymentMethod = (int)paymentMethod,
            ReferenceNumber = referenceNumber,
            AmountTendered = amountTendered,
            ChangeAmount = change,
            Status = PosPolicy.PostedStatus,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.PosTransactions.Add(posTransaction);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (discountApproval is not null)
        {
            discountApproval.ReferenceId = posTransaction.Id;
        }

        var postedMovements = new List<(StockMovement Movement, Part Part, decimal UnitPrice, decimal LineTotal, int Quantity)>();

        foreach (var group in groupedLines)
        {
            var part = parts[group.PartId];
            var unitPrice = group.UnitPrice ?? part.SellingPrice;
            var lineTotal = Round(group.Quantity * unitPrice);

            var posted = await _stockService.PostWithoutApprovalAsync(
                dbContext,
                new StockMovementRequest(
                    branchId,
                    part.Id,
                    MovementType.Issue,
                    group.Quantity,
                    StockReferenceType.PosSale,
                    posTransaction.Id,
                    $"POS sale {posNumber} - {part.PartNo} x{group.Quantity}",
                    null),
                cancellationToken: cancellationToken);

            var movement = posted.Movement
                ?? throw new InvalidOperationException($"The stock movement for {part.PartNo} was not posted.");

            postedMovements.Add((movement, part, unitPrice, lineTotal, group.Quantity));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var saleItems = new List<PosSaleItemView>();

        foreach (var (movement, part, unitPrice, lineTotal, quantity) in postedMovements)
        {
            saleItems.Add(new PosSaleItemView(
                part.Id,
                part.PartNo,
                part.Name,
                quantity,
                unitPrice,
                lineTotal,
                movement.Id));

            dbContext.PosTransactionItems.Add(new PosTransactionItem
            {
                PosTransactionId = posTransaction.Id,
                PartId = part.Id,
                Quantity = quantity,
                UnitPrice = unitPrice,
                LineTotal = lineTotal,
                StockMovementId = movement.Id,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var invoiceNo = await _documentNumbers.NextAsync(
            dbContext, DocumentTypes.Invoice, branchId, cancellationToken);

        var invoiceDate = DateOnly.FromDateTime(now);
        DateOnly? dueDate = isOnAccount && accountCustomer is not null
            ? invoiceDate.AddDays(accountCustomer.PaymentTermsDays > 0
                ? accountCustomer.PaymentTermsDays
                : InvoicePolicy.CompanyAccountDueDays)
            : null;

        var invoice = new Invoice
        {
            BranchId = branchId,
            InvoiceNo = invoiceNo,
            RepairOrderId = null,
            CustomerId = request.CustomerId,
            IssuedBy = userId,
            InvoiceDate = invoiceDate,
            DueDate = dueDate,
            BillingType = InvoicePolicy.BillingTypePosSale,
            PartsSubtotal = subtotal,
            LaborSubtotal = 0,
            DiscountAmount = discountAmount,
            DiscountReason = null,
            VatRate = vatRate,
            VatAmount = vatAmount,
            TotalAmount = totalAmount,
            AmountPaid = isOnAccount ? 0m : totalAmount,
            Balance = isOnAccount ? totalAmount : 0m,
            PaymentStatus = isOnAccount
                ? (int)InvoicePaymentStatus.Unpaid
                : (int)InvoicePaymentStatus.Paid,
            PosTransactionId = posTransaction.Id,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Invoices.Add(invoice);
        await dbContext.SaveChangesAsync(cancellationToken);

        int paymentId = 0;
        var paymentNo = string.Empty;
        var receiptUrl = $"/invoices/{invoice.Id}";

        if (!isOnAccount)
        {
            paymentNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Receipt, branchId, cancellationToken);

            var payment = new Payment
            {
                PaymentNo = paymentNo,
                InvoiceId = invoice.Id,
                Amount = totalAmount,
                PaymentMethod = (int)paymentMethod,
                ReferenceNumber = referenceNumber,
                AmountTendered = amountTendered,
                ChangeGiven = change,
                ReceivedBy = userId,
                PaidAt = now,
                Status = PaymentPolicy.PostedStatus,
                CreatedAt = now,
                UpdatedAt = now
            };

            dbContext.Payments.Add(payment);
            await dbContext.SaveChangesAsync(cancellationToken);

            paymentId = payment.Id;
            receiptUrl = $"/receipts/{payment.Id}";
        }

        if (overriddenCurrentBalance is decimal prevBalance && accountCustomer is not null && accountCustomer.CreditLimit.HasValue)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                BranchId = branchId,
                UserId = userId,
                Action = "CreditLimitOverride",
                TableName = "PosTransactions",
                RecordId = posTransaction.Id,
                RecordLabel = posNumber,
                Description = $"Overrode credit limit of \u20B1{accountCustomer.CreditLimit.Value:N2} for {accountCustomer.Name} ({accountCustomer.CustomerNo}) on {posNumber}. Prior balance: \u20B1{prevBalance:N2}, sale total: \u20B1{totalAmount:N2}.",
                CreatedAt = now
            });
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "PosSalePosted",
            TableName = "PosTransactions",
            RecordId = posTransaction.Id,
            RecordLabel = posNumber,
            Description = $"POS sale {posNumber} posted for {Round(totalAmount)}.",
            NewValues = $"{{\"PosNumber\":\"{posNumber}\",\"TotalAmount\":{totalAmount}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PosSaleResult(
            posTransaction.Id,
            posNumber,
            invoice.Id,
            invoiceNo,
            paymentId,
            paymentNo,
            receiptUrl,
            subtotal,
            discountAmount,
            vatRate,
            vatAmount,
            totalAmount,
            (int)paymentMethod,
            amountTendered,
            change,
            saleItems);
    }

    public async Task<PosTransactionPage> GetTransactionsAsync(
        PosTransactionListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        EnsureViewer();
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? branchId = canSelectBranch
            ? (filter.BranchId is > 0 ? filter.BranchId : null)
            : RequireBranchId();
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var term = filter.Search?.Trim();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.PosTransactions
            .AsNoTracking()
            .Include(transaction => transaction.Branch)
            .Include(transaction => transaction.Customer)
            .Include(transaction => transaction.Cashier)
            .Include(transaction => transaction.Items)
                .ThenInclude(item => item.Part)
            .Where(transaction => !transaction.IsDeleted)
            .AsQueryable();

        if (branchId is int scopedBranchId)
        {
            query = query.Where(transaction => transaction.BranchId == scopedBranchId);
        }

        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = $"%{term}%";
            query = query.Where(transaction =>
                EF.Functions.Like(transaction.PosNumber, pattern) ||
                EF.Functions.Like(transaction.Customer!.Name, pattern) ||
                EF.Functions.Like(transaction.Cashier!.FullName, pattern));
        }

        if (filter.Status is int status)
        {
            query = query.Where(transaction => transaction.Status == status);
        }

        if (filter.PaymentMethod is int paymentMethod)
        {
            query = query.Where(transaction => transaction.PaymentMethod == paymentMethod);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var transactions = await query
            .OrderByDescending(transaction => transaction.CreatedAt)
            .ThenByDescending(transaction => transaction.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = transactions.Select(transaction =>
        {
            var activeItems = transaction.Items.Where(item => !item.IsDeleted).ToList();
            var summary = BuildItemSummary(activeItems);

            return new PosTransactionRow(
                transaction.Id,
                transaction.PosNumber,
                transaction.CreatedAt,
                transaction.Customer?.Name,
                transaction.Cashier!.FullName,
                transaction.Subtotal,
                transaction.DiscountAmount,
                transaction.VatAmount,
                transaction.TotalAmount,
                transaction.PaymentMethod,
                PaymentMethodExtensions.ToPaymentMethodText(transaction.PaymentMethod),
                transaction.Status,
                StatusText(transaction.Status),
                activeItems.Sum(item => item.Quantity),
                summary,
                transaction.Branch?.Name ?? "—",
                transaction.Branch?.BranchCode ?? "—");
        }).ToList();

        return new PosTransactionPage(items, totalCount, page, pageSize);
    }

    public async Task<PosTransactionSummary> GetTransactionSummaryAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canSelectBranch
            ? (branchId is > 0 ? branchId : null)
            : RequireBranchId();

        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.PosTransactions
            .AsNoTracking()
            .Where(transaction => !transaction.IsDeleted);

        if (scopedBranchId is int id)
        {
            query = query.Where(transaction => transaction.BranchId == id);
        }

        var todaysTransactions = await query
            .Where(transaction =>
                transaction.CreatedAt >= today &&
                transaction.CreatedAt < tomorrow)
            .Select(transaction => new { transaction.TotalAmount, transaction.PaymentMethod })
            .ToListAsync(cancellationToken);

        var salesToday = todaysTransactions.Sum(transaction => transaction.TotalAmount);
        var cashToday = todaysTransactions
            .Where(transaction => transaction.PaymentMethod == (int)PaymentMethod.Cash)
            .Sum(transaction => transaction.TotalAmount);
        var electronicToday = todaysTransactions
            .Where(transaction => transaction.PaymentMethod is (int)PaymentMethod.GCash or (int)PaymentMethod.Card)
            .Sum(transaction => transaction.TotalAmount);

        var transactionCount = await query.CountAsync(cancellationToken);

        return new PosTransactionSummary(
            salesToday,
            todaysTransactions.Count,
            cashToday,
            electronicToday,
            transactionCount);
    }

    private static string BuildItemSummary(IReadOnlyList<PosTransactionItem> items)
    {
        if (items.Count == 0)
        {
            return "No items";
        }

        var firstName = items[0].Part?.Name ?? items[0].Part?.PartNo ?? "Part";
        return items.Count == 1 ? firstName : $"{firstName}, +{items.Count - 1} more";
    }

    public async Task<PosTransactionDetailView?> GetTransactionAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        EnsureViewer();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var transaction = await dbContext.PosTransactions
            .AsNoTracking()
            .Include(transaction => transaction.Branch)
            .Include(transaction => transaction.Customer)
            .Include(transaction => transaction.Cashier)
            .FirstOrDefaultAsync(transaction => transaction.Id == id && !transaction.IsDeleted, cancellationToken);

        if (transaction is null)
        {
            return null;
        }

        if (!_currentUser.HasPermission(Permissions.BranchesViewAll) &&
            _currentUser.BranchId is int userBranchId &&
            transaction.BranchId != userBranchId)
        {
            throw new UnauthorizedAccessException("You can only view POS transactions for your branch.");
        }

        var items = await dbContext.PosTransactionItems
            .AsNoTracking()
            .Include(item => item.Part)
            .Where(item => item.PosTransactionId == id && !item.IsDeleted)
            .OrderBy(item => item.Id)
            .Select(item => new PosTransactionItemView(
                item.PartId,
                item.Part.PartNo,
                item.Part.Name,
                item.Quantity,
                item.UnitPrice,
                item.LineTotal,
                item.StockMovementId,
                item.CreatedAt))
            .ToListAsync(cancellationToken);

        var payment = await dbContext.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)!
            .FirstOrDefaultAsync(p =>
                p.Invoice!.PosTransactionId == id && !p.IsDeleted, cancellationToken);

        return new PosTransactionDetailView(
            transaction.Id,
            transaction.PosNumber,
            transaction.CreatedAt,
            transaction.CustomerId,
            transaction.Customer?.Name,
            transaction.Cashier!.FullName,
            transaction.Subtotal,
            transaction.DiscountAmount,
            transaction.VatAmount,
            transaction.TotalAmount,
            transaction.PaymentMethod,
            PaymentMethodExtensions.ToPaymentMethodText(transaction.PaymentMethod),
            transaction.AmountTendered,
            transaction.ChangeAmount,
            transaction.ReferenceNumber,
            payment?.Id,
            payment?.PaymentNo,
            payment?.Invoice?.Id,
            payment?.Invoice?.InvoiceNo,
            transaction.Status,
            StatusText(transaction.Status),
            payment?.Invoice?.AmountPaid ?? 0m,
            items,
            transaction.Branch?.Name ?? "—",
            transaction.Branch?.BranchCode ?? "—");
    }

    private void EnsureViewer()
    {
        if (!_currentUser.HasPermission(Permissions.PosView) &&
            !_currentUser.HasPermission(Permissions.PosSale))
        {
            throw new UnauthorizedAccessException("You do not have permission to view POS transactions.");
        }
    }

    private void EnsureCashier()
    {
        _currentUser.EnsurePermission(Permissions.PosSale);
    }

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static int ValidatePaymentMethod(int paymentMethod)
    {
        if (!Enum.IsDefined(typeof(PaymentMethod), paymentMethod))
        {
            throw new InvalidOperationException("Unknown payment method.");
        }

        return paymentMethod;
    }

    private static string? NormalizeReference(string? referenceNumber) =>
        string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();

    private static string StatusText(int status) =>
        status switch
        {
            PosPolicy.PostedStatus => "Posted",
            _ => "Posted"
        };
}
