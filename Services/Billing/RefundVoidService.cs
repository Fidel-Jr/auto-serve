using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.PointOfSale;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using RefundVoidEntity = AutoServe.Entities.Billing.RefundVoid;

namespace AutoServe.Services.Billing;

public static class RefundVoidPolicy
{
    public const int PostedStatus = PaymentPolicy.PostedStatus;
}

public sealed record RefundVoidRequestView(
    int Id,
    int ActionType,
    string ActionTypeText,
    int RecordType,
    int RecordId,
    string RecordLabel,
    string Detail,
    decimal Amount,
    string Reason,
    string RequestedByName,
    DateTime CreatedAt,
    int Status,
    string StatusText,
    bool CanDecide,
    string OpenHref);

public sealed record RefundVoidDecisionView(
    int Id,
    int ActionType,
    string ActionTypeText,
    string RecordLabel,
    string Detail,
    decimal Amount,
    string Reason,
    string RequestedByName,
    DateTime CreatedAt,
    bool CanDecide);

public interface IRefundVoidService
{
    Task<int> RequestVoidAsync(
        int invoiceId,
        string reason,
        CancellationToken cancellationToken = default);

    Task<int> RequestRefundAsync(
        int invoiceId,
        decimal amount,
        string reason,
        CancellationToken cancellationToken = default);

    Task ApproveAsync(
        int refundVoidId,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task RejectAsync(
        int refundVoidId,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task<RefundVoidDecisionView?> GetDecisionViewAsync(
        int refundVoidId,
        int? viewerId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefundVoidRequestView>> GetPendingAsync(
        int? branchId,
        CancellationToken cancellationToken = default);

    Task<bool> CanRequestVoidAsync(
        int invoiceId,
        CancellationToken cancellationToken = default);

    Task<bool> CanRequestRefundAsync(
        int invoiceId,
        CancellationToken cancellationToken = default);

    Task<decimal> GetMaxRefundAmountAsync(
        int invoiceId,
        CancellationToken cancellationToken = default);
}

public sealed class RefundVoidService : IRefundVoidService
{
    private static readonly string[] RequesterRoles =
    {
        RoleNames.Cashier,
        RoleNames.BranchManager
    };

    private static readonly string[] ApproverRoles =
    {
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly IStockService _stockService;

    public RefundVoidService(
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

    public async Task<int> RequestVoidAsync(
        int invoiceId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        EnsureRequester();
        var trimmedReason = RequireReason(reason);
        var branchId = RequireBranchId();
        var userId = RequireUserId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var invoice = await dbContext.Invoices
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId && candidate.BranchId == branchId, cancellationToken)
            ?? throw new InvalidOperationException("The invoice was not found in your branch.");

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Voided)
        {
            throw new InvalidOperationException("This invoice is already voided.");
        }

        if (!CanVoid(invoice))
        {
            throw new InvalidOperationException(
                "Only an invoice with no payments can be voided.");
        }

        var alreadyPending = await dbContext.ApprovalRequests
            .AsNoTracking()
            .AnyAsync(request =>
                request.BranchId == branchId &&
                request.RequestType == ApprovalRequestTypes.VoidInvoice &&
                request.ReferenceType == ApprovalReferenceTypes.Invoice &&
                request.ReferenceId == invoice.Id &&
                request.Status == ApprovalRequestStatus.Pending, cancellationToken);

        if (alreadyPending)
        {
            throw new InvalidOperationException(
                "A void request for this invoice is already pending approval.");
        }

        var now = DateTime.UtcNow;

        var approval = new ApprovalRequest
        {
            BranchId = branchId,
            RequestType = ApprovalRequestTypes.VoidInvoice,
            ReferenceType = ApprovalReferenceTypes.Invoice,
            ReferenceId = invoice.Id,
            Amount = Round(invoice.TotalAmount),
            Reason = trimmedReason,
            RequestedBy = userId,
            Status = ApprovalRequestStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.ApprovalRequests.Add(approval);
        await dbContext.SaveChangesAsync(cancellationToken);

        var refundVoid = new RefundVoidEntity
        {
            ActionType = RefundVoidAction.Void,
            RecordType = RefundVoidRecordType.Invoice,
            RecordId = invoice.Id,
            Amount = Round(invoice.TotalAmount),
            Reason = trimmedReason,
            RequestedBy = userId,
            ApprovalRequestId = approval.Id,
            CreatedAt = now
        };

        dbContext.RefundVoids.Add(refundVoid);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "VoidRequested",
            TableName = "RefundsVoids",
            RecordId = refundVoid.Id,
            RecordLabel = invoice.InvoiceNo,
            Description = $"Void requested for {invoice.InvoiceNo} ({Peso(invoice.TotalAmount)}).",
            NewValues = $"{{\"InvoiceId\":{invoice.Id},\"Amount\":{invoice.TotalAmount}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return refundVoid.Id;
    }

    public async Task<int> RequestRefundAsync(
        int invoiceId,
        decimal amount,
        string reason,
        CancellationToken cancellationToken = default)
    {
        EnsureRequester();
        var trimmedReason = RequireReason(reason);
        var branchId = RequireBranchId();
        var userId = RequireUserId();
        var refundAmount = Round(amount);

        if (refundAmount <= 0m)
        {
            throw new InvalidOperationException("The refund amount must be greater than zero.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var invoice = await dbContext.Invoices
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId && candidate.BranchId == branchId, cancellationToken)
            ?? throw new InvalidOperationException("The invoice was not found in your branch.");

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Voided)
        {
            throw new InvalidOperationException("A voided invoice cannot be refunded.");
        }

        if (invoice.AmountPaid <= 0m)
        {
            throw new InvalidOperationException("This invoice has no payment to refund.");
        }

        if (refundAmount > invoice.AmountPaid)
        {
            throw new InvalidOperationException(
                $"The refund amount cannot be more than the amount paid of {Peso(invoice.AmountPaid)}.");
        }

        var alreadyPending = await dbContext.ApprovalRequests
            .AsNoTracking()
            .AnyAsync(request =>
                request.BranchId == branchId &&
                request.RequestType == ApprovalRequestTypes.Refund &&
                request.ReferenceType == ApprovalReferenceTypes.Invoice &&
                request.ReferenceId == invoice.Id &&
                request.Status == ApprovalRequestStatus.Pending, cancellationToken);

        if (alreadyPending)
        {
            throw new InvalidOperationException(
                "A refund request for this invoice is already pending approval.");
        }

        var now = DateTime.UtcNow;

        var approval = new ApprovalRequest
        {
            BranchId = branchId,
            RequestType = ApprovalRequestTypes.Refund,
            ReferenceType = ApprovalReferenceTypes.Invoice,
            ReferenceId = invoice.Id,
            Amount = refundAmount,
            Reason = trimmedReason,
            RequestedBy = userId,
            Status = ApprovalRequestStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.ApprovalRequests.Add(approval);
        await dbContext.SaveChangesAsync(cancellationToken);

        var refundVoid = new RefundVoidEntity
        {
            ActionType = RefundVoidAction.Refund,
            RecordType = RefundVoidRecordType.Invoice,
            RecordId = invoice.Id,
            Amount = refundAmount,
            Reason = trimmedReason,
            RequestedBy = userId,
            ApprovalRequestId = approval.Id,
            CreatedAt = now
        };

        dbContext.RefundVoids.Add(refundVoid);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "RefundRequested",
            TableName = "RefundsVoids",
            RecordId = refundVoid.Id,
            RecordLabel = invoice.InvoiceNo,
            Description = $"Refund requested for {invoice.InvoiceNo} ({Peso(refundAmount)}).",
            NewValues = $"{{\"InvoiceId\":{invoice.Id},\"Amount\":{refundAmount}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return refundVoid.Id;
    }

    public async Task ApproveAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var refundVoid = await LoadPending(approvalRequestId, cancellationToken);
        var request = refundVoid.ApprovalRequest
            ?? throw new InvalidOperationException(
                $"Refund/void #{approvalRequestId} has no approval request.");
        EnsureApprover(refundVoid);

        if (refundVoid.ActionType == RefundVoidAction.Void)
        {
            await ApproveVoidAsync(request, remarks, cancellationToken);
            return;
        }

        await ApproveRefundAsync(request, remarks, cancellationToken);
    }

    public async Task RejectAsync(
        int approvalRequestId,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var refundVoid = await LoadPending(approvalRequestId, cancellationToken);
        var request = refundVoid.ApprovalRequest
            ?? throw new InvalidOperationException(
                $"Refund/void #{approvalRequestId} has no approval request.");
        EnsureApprover(refundVoid);
        var trimmed = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        if (trimmed is null)
        {
            throw new InvalidOperationException("Enter a reason for rejecting the request.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var approvalRequest = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(candidate => candidate.Id == request.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Approval request #{request.Id} was not found.");

        if (approvalRequest.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        var now = DateTime.UtcNow;
        approvalRequest.Status = ApprovalRequestStatus.Rejected;
        approvalRequest.DecidedBy = _currentUser.UserId;
        approvalRequest.DecidedAt = now;
        approvalRequest.DecisionRemarks = trimmed;
        approvalRequest.IsSelfApproved = false;
        approvalRequest.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = approvalRequest.BranchId,
            UserId = _currentUser.UserId ?? 0,
            Action = refundVoid.ActionType == RefundVoidAction.Void ? "VoidRejected" : "RefundRejected",
            TableName = "ApprovalRequests",
            RecordId = approvalRequest.Id,
            RecordLabel = $"#{approvalRequest.Id}",
            Description = $"{(refundVoid.ActionType == RefundVoidAction.Void ? "Void" : "Refund")} request #{approvalRequest.Id} rejected.",
            NewValues = $"{{\"Status\":\"Rejected\",\"Reason\":{JsonEncode(trimmed)}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<RefundVoidDecisionView?> GetDecisionViewAsync(
        int refundVoidId,
        int? viewerId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var refundVoid = await dbContext.RefundVoids
            .AsNoTracking()
            .Include(candidate => candidate.RequestedByUser)
            .Include(candidate => candidate.ApprovalRequest)!
                .ThenInclude(request => request!.RequestedByUser)
            .FirstOrDefaultAsync(candidate => candidate.Id == refundVoidId, cancellationToken);

        if (refundVoid is null || refundVoid.ApprovalRequest is null)
        {
            return null;
        }

        var request = refundVoid.ApprovalRequest;
        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Where(candidate => candidate.Id == request.ReferenceId)
            .Select(candidate => new { candidate.InvoiceNo, customerName = candidate.Customer!.Name })
            .FirstOrDefaultAsync(cancellationToken);

        var viewerIdValue = viewerId;
        var canDecide = viewerIdValue is not null;

        return new RefundVoidDecisionView(
            refundVoid.Id,
            refundVoid.ActionType,
            ActionTypeText(refundVoid.ActionType),
            invoice?.InvoiceNo ?? $"Invoice #{request.ReferenceId}",
            invoice?.customerName ?? "Unknown customer",
            refundVoid.Amount,
            refundVoid.Reason,
            refundVoid.RequestedByUser?.FullName ?? "Unknown user",
            request.CreatedAt,
            canDecide);
    }

    public async Task<IReadOnlyList<RefundVoidRequestView>> GetPendingAsync(
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        var scopedBranchId = ResolveBranchId(branchId);
        var viewerId = _currentUser.UserId;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var requests = await dbContext.ApprovalRequests
            .AsNoTracking()
            .Include(request => request.Branch)
            .Include(request => request.RequestedByUser)
            .Where(request =>
                request.Status == ApprovalRequestStatus.Pending &&
                (request.RequestType == ApprovalRequestTypes.VoidInvoice ||
                 request.RequestType == ApprovalRequestTypes.Refund) &&
                request.ReferenceType == ApprovalReferenceTypes.Invoice &&
                (!scopedBranchId.HasValue || request.BranchId == scopedBranchId.Value))
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .ToListAsync(cancellationToken);

        if (requests.Count == 0)
        {
            return Array.Empty<RefundVoidRequestView>();
        }

        var invoiceIds = requests.Select(request => request.ReferenceId).Distinct().ToList();
        var invoices = await dbContext.Invoices
            .AsNoTracking()
            .Where(invoice => invoiceIds.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);

        return requests
            .Select(request => ToRow(request, invoices, viewerId))
            .ToList();
    }

    public Task<bool> CanRequestVoidAsync(
        int invoiceId,
        CancellationToken cancellationToken = default)
    {
        return CanRequestVoidAsyncInternal(invoiceId, cancellationToken);
    }

    public Task<bool> CanRequestRefundAsync(
        int invoiceId,
        CancellationToken cancellationToken = default)
    {
        return CanRequestRefundAsyncInternal(invoiceId, cancellationToken);
    }

    public Task<decimal> GetMaxRefundAmountAsync(
        int invoiceId,
        CancellationToken cancellationToken = default)
    {
        return GetMaxRefundAmountAsyncInternal(invoiceId, cancellationToken);
    }

    private async Task<bool> CanRequestVoidAsyncInternal(
        int invoiceId,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId && candidate.BranchId == branchId, cancellationToken);

        return invoice is not null &&
            invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided &&
            CanVoid(invoice);
    }

    private async Task<bool> CanRequestRefundAsyncInternal(
        int invoiceId,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId && candidate.BranchId == branchId, cancellationToken);

        return invoice is not null &&
            invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided &&
            invoice.AmountPaid > 0m;
    }

    private async Task<decimal> GetMaxRefundAmountAsyncInternal(
        int invoiceId,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == invoiceId && candidate.BranchId == branchId, cancellationToken);

        return invoice is null ? 0m : invoice.AmountPaid;
    }

    private static bool CanVoid(Invoice invoice) =>
        invoice.PaymentStatus != (int)InvoicePaymentStatus.Paid &&
        invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided &&
        invoice.AmountPaid == 0m;

    private async Task ApproveVoidAsync(
        ApprovalRequest approval,
        string? remarks,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var request = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(candidate => candidate.Id == approval.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Approval request #{approval.Id} was not found.");

        if (request.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        var invoice = await dbContext.Invoices
            .FirstOrDefaultAsync(candidate => candidate.Id == request.ReferenceId && candidate.BranchId == request.BranchId, cancellationToken)
            ?? throw new InvalidOperationException("The invoice was not found.");

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Voided)
        {
            throw new InvalidOperationException("This invoice is already voided.");
        }

        if (!CanVoid(invoice))
        {
            throw new InvalidOperationException(
                "Only an invoice with no payments can be voided.");
        }

        var now = DateTime.UtcNow;
        invoice.PaymentStatus = (int)InvoicePaymentStatus.Voided;
        invoice.UpdatedAt = now;

        var selfApproved = request.RequestedBy == _currentUser.UserId;

        request.Status = ApprovalRequestStatus.Approved;
        request.DecidedBy = _currentUser.UserId;
        request.DecidedAt = now;
        request.DecisionRemarks = NormalizeRemarks(remarks);
        request.IsSelfApproved = selfApproved;
        request.UpdatedAt = now;

        await EnsureRefundVoidRecord(dbContext, request, invoice, cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = request.BranchId,
            UserId = _currentUser.UserId ?? 0,
            Action = selfApproved ? "VoidSelfApproved" : "VoidApproved",
            TableName = "Invoices",
            RecordId = invoice.Id,
            RecordLabel = invoice.InvoiceNo,
            Description = $"Void approved for {invoice.InvoiceNo}. Invoice is now voided.",
            NewValues = $"{{\"PaymentStatus\":\"Voided\",\"InvoiceId\":{invoice.Id}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ApproveRefundAsync(
        ApprovalRequest approval,
        string? remarks,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var request = await dbContext.ApprovalRequests
            .FirstOrDefaultAsync(candidate => candidate.Id == approval.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Approval request #{approval.Id} was not found.");

        if (request.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        var invoice = await dbContext.Invoices
            .FirstOrDefaultAsync(candidate => candidate.Id == request.ReferenceId && candidate.BranchId == request.BranchId, cancellationToken)
            ?? throw new InvalidOperationException("The invoice was not found.");

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Voided)
        {
            throw new InvalidOperationException("A voided invoice cannot be refunded.");
        }

        var refundAmount = Round(request.Amount);
        if (refundAmount <= 0m)
        {
            throw new InvalidOperationException("The refund amount must be greater than zero.");
        }

        if (refundAmount > invoice.AmountPaid)
        {
            throw new InvalidOperationException(
                $"The refund amount cannot be more than the amount paid of {Peso(invoice.AmountPaid)}.");
        }

        var now = DateTime.UtcNow;
        var branchId = request.BranchId;
        var approverId = RequireUserId();

        var payment = new Payment
        {
            PaymentNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Receipt, branchId, cancellationToken),
            InvoiceId = invoice.Id,
            Amount = -refundAmount,
            PaymentMethod = (int)PaymentMethod.Cash,
            ReferenceNumber = null,
            AmountTendered = null,
            ChangeGiven = null,
            ReceivedBy = approverId,
            PaidAt = now,
            Status = RefundVoidPolicy.PostedStatus,
            Remarks = "Refund",
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Payments.Add(payment);

        invoice.AmountPaid = Round(invoice.AmountPaid - refundAmount);
        invoice.Balance = Round(invoice.TotalAmount - invoice.AmountPaid);
        invoice.PaymentStatus = invoice.Balance <= 0m
            ? (int)InvoicePaymentStatus.Paid
            : invoice.AmountPaid <= 0m
                ? (int)InvoicePaymentStatus.Unpaid
                : (int)InvoicePaymentStatus.PartiallyPaid;
        invoice.UpdatedAt = now;

        if (invoice.BillingType == InvoicePolicy.BillingTypePosSale && invoice.PosTransactionId is int posId)
        {
            var items = await dbContext.PosTransactionItems
                .Include(item => item.Part)
                .Where(item => item.PosTransactionId == posId && !item.IsDeleted)
                .ToListAsync(cancellationToken);

            foreach (var item in items)
            {
                await _stockService.PostWithoutApprovalAsync(
                    dbContext,
                    new StockMovementRequest(
                        branchId,
                        item.PartId,
                        MovementType.Return,
                        item.Quantity,
                        StockReferenceType.PosSale,
                        posId,
                        $"Refund for {invoice.InvoiceNo} - {item.Part?.PartNo ?? $"#{item.PartId}"}"),
                    cancellationToken: cancellationToken);
            }
        }

        var selfApproved = request.RequestedBy == approverId;

        request.Status = ApprovalRequestStatus.Approved;
        request.DecidedBy = approverId;
        request.DecidedAt = now;
        request.DecisionRemarks = NormalizeRemarks(remarks);
        request.IsSelfApproved = selfApproved;
        request.UpdatedAt = now;

        await EnsureRefundVoidRecord(dbContext, request, invoice, cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = request.BranchId,
            UserId = approverId,
            Action = selfApproved ? "RefundSelfApproved" : "RefundApproved",
            TableName = "Invoices",
            RecordId = invoice.Id,
            RecordLabel = invoice.InvoiceNo,
            Description = $"Refund approved for {invoice.InvoiceNo} ({Peso(refundAmount)}).",
            NewValues = $"{{\"InvoiceId\":{invoice.Id},\"RefundAmount\":{refundAmount},\"AmountPaid\":{invoice.AmountPaid},\"Balance\":{invoice.Balance}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task EnsureRefundVoidRecord(
        AppDbContext dbContext,
        ApprovalRequest request,
        Invoice invoice,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.RefundVoids
            .FirstOrDefaultAsync(candidate => candidate.ApprovalRequestId == request.Id, cancellationToken);

        if (existing is null)
        {
            dbContext.RefundVoids.Add(new RefundVoidEntity
            {
                ActionType = request.RequestType == ApprovalRequestTypes.VoidInvoice
                    ? RefundVoidAction.Void
                    : RefundVoidAction.Refund,
                RecordType = RefundVoidRecordType.Invoice,
                RecordId = invoice.Id,
                Amount = request.Amount,
                Reason = request.Reason,
                RequestedBy = request.RequestedBy,
                ApprovalRequestId = request.Id,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    private async Task<RefundVoidEntity> LoadPending(
        int refundVoidId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var refundVoid = await dbContext.RefundVoids
            .AsNoTracking()
            .Include(candidate => candidate.ApprovalRequest)!
                .ThenInclude(request => request!.RequestedByUser)
            .FirstOrDefaultAsync(candidate => candidate.Id == refundVoidId, cancellationToken)
            ?? throw new InvalidOperationException($"Refund/void #{refundVoidId} was not found.");

        if (refundVoid.ApprovalRequest is null)
        {
            throw new InvalidOperationException($"Refund/void #{refundVoidId} has no approval request.");
        }

        var request = refundVoid.ApprovalRequest;

        if (request.Status != ApprovalRequestStatus.Pending)
        {
            throw new InvalidOperationException("This request has already been decided.");
        }

        if (request.RequestType is not (ApprovalRequestTypes.VoidInvoice or ApprovalRequestTypes.Refund))
        {
            throw new InvalidOperationException(
                $"{RefundVoidActionText(request.RequestType)} requests are not decided here.");
        }

        if (request.BranchId != RequireBranchId())
        {
            throw new UnauthorizedAccessException(
                "You can only decide void and refund requests raised in your own branch.");
        }

        return refundVoid;
    }

    private void EnsureApprover(RefundVoidEntity refundVoid)
    {
        var roleName = _currentUser.RoleName;
        var isVoid = refundVoid.ActionType == RefundVoidAction.Void;
        var permission = isVoid
            ? Permissions.ApprovalsApproveVoid
            : Permissions.ApprovalsApproveRefund;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !ApproverRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                isVoid
                    ? "Only a Branch Manager can decide void requests."
                    : "Only a Branch Manager can decide refund requests.");
        }

        _currentUser.EnsurePermission(permission);
    }

    private void EnsureRequester()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !RequesterRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Cashier or a Branch Manager can request voids and refunds.");
        }
    }

    private static string RequireReason(string reason)
    {
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (trimmed is null)
        {
            throw new InvalidOperationException("A reason is required.");
        }

        return trimmed;
    }

    private static string NormalizeRemarks(string? remarks) =>
        string.IsNullOrWhiteSpace(remarks) ? string.Empty : remarks.Trim();

    private static string JsonEncode(string? value) =>
        value is null ? "null" : "\"" + value.Replace("\"", "\\\"") + "\"";

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string ActionTypeText(int actionType) =>
        actionType switch
        {
            RefundVoidAction.Void => "Void",
            RefundVoidAction.Refund => "Refund",
            _ => "Request"
        };

    private static string RefundVoidActionText(int requestType) =>
        requestType switch
        {
            ApprovalRequestTypes.VoidInvoice => "Void invoice",
            ApprovalRequestTypes.Refund => "Refund",
            _ => "Request"
        };

    private static string StatusText(int status) =>
        status switch
        {
            ApprovalRequestStatus.Pending => "Pending",
            ApprovalRequestStatus.Approved => "Approved",
            ApprovalRequestStatus.Rejected => "Rejected",
            _ => "Unknown"
        };

    private static RefundVoidRequestView ToRow(
        ApprovalRequest request,
        IReadOnlyDictionary<int, Invoice> invoices,
        int? viewerId)
    {
        var invoice = invoices.TryGetValue(request.ReferenceId, out var inv) ? inv : null;
        var canDecide = viewerId is not null && request.Status == ApprovalRequestStatus.Pending;

        return new RefundVoidRequestView(
            request.Id,
            request.RequestType == ApprovalRequestTypes.VoidInvoice
                ? RefundVoidAction.Void
                : RefundVoidAction.Refund,
            ActionTypeText(request.RequestType == ApprovalRequestTypes.VoidInvoice
                ? RefundVoidAction.Void : RefundVoidAction.Refund),
            RefundVoidRecordType.Invoice,
            request.ReferenceId,
            invoice?.InvoiceNo ?? $"Invoice #{request.ReferenceId}",
            $"{invoice?.Customer?.Name ?? "Unknown customer"} · {request.Reason}",
            request.Amount,
            request.Reason,
            request.RequestedByUser?.FullName ?? "Unknown user",
            request.CreatedAt,
            request.Status,
            StatusText(request.Status),
            canDecide,
            $"/invoices/{request.ReferenceId}");
    }

    private int? ResolveBranchId(int? requestedBranchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return requestedBranchId;
        }

        return RequireBranchId();
    }

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");
}
