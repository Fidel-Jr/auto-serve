using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;
using InvoiceEntity = AutoServe.Entities.Billing.Invoice;

namespace AutoServe.Services.Billing;

public static class PaymentPolicy
{
    public const int PostedStatus = 1;
    public const int ReferenceNumberMaxLength = 50;
}

public sealed record RecordPaymentRequest(
    int InvoiceId,
    int PaymentMethod,
    decimal Amount,
    string? ReferenceNumber,
    decimal? AmountTendered);

public sealed record RecordPaymentResult(
    int PaymentId,
    string PaymentNo,
    int InvoiceId,
    string InvoiceNo,
    decimal Amount,
    decimal ChangeGiven,
    decimal AmountPaid,
    decimal Balance,
    int PaymentStatus);

public sealed record ReceiptItemView(
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record ReceiptView(
    int PaymentId,
    int InvoiceId,
    string ReceiptNo,
    DateTime PaidAt,
    string PaymentMethodText,
    decimal Amount,
    decimal? AmountTendered,
    decimal? ChangeGiven,
    string? ReferenceNumber,
    string ReceivedByName,
    string InvoiceNo,
    string CustomerName,
    string CustomerNo,
    string VehicleDescription,
    string VehiclePlate,
    string RoNumber,
    string BranchName,
    string BranchCode,
    string BranchAddress,
    string BranchContactNumber,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal Balance,
    int PaymentStatus,
    string PaymentStatusText,
    IReadOnlyList<ReceiptItemView>? Items = null);

public interface IPaymentService
{
    Task<RecordPaymentResult> RecordAsync(
        RecordPaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<ReceiptView?> GetReceiptAsync(
        int paymentId,
        CancellationToken cancellationToken = default);
}

public sealed class PaymentService : IPaymentService
{
    private static readonly string[] RecordingRoles =
    {
        RoleNames.Cashier,
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IDocumentNumberService _documentNumbers;

    public PaymentService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IDocumentNumberService documentNumbers)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _documentNumbers = documentNumbers;
    }

    public Task<RecordPaymentResult> RecordAsync(
        RecordPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureRecorder();

        return _documentNumbers.ExecuteWithRetryAsync(
            () => RecordOnceAsync(request, cancellationToken),
            cancellationToken);
    }

    private async Task<RecordPaymentResult> RecordOnceAsync(
        RecordPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var branchId = RequireBranchId();
        var userId = RequireUserId();

        var method = ValidateMethod(request.PaymentMethod);
        var amount = Round(request.Amount);

        if (amount <= 0m)
        {
            throw new InvalidOperationException("The payment amount must be greater than zero.");
        }

        var referenceNumber = NormalizeReference(request.ReferenceNumber);

        if (method is not (PaymentMethod.Cash or PaymentMethod.OnAccount) && referenceNumber is null)
        {
            throw new InvalidOperationException(
                $"A reference number is required for {method.ToMethodText()} payments.");
        }

        decimal? amountTendered = null;
        decimal? changeGiven = null;

        if (method is PaymentMethod.Cash)
        {
            if (request.AmountTendered is not decimal tendered)
            {
                throw new InvalidOperationException(
                    "The amount tendered is required for cash payments.");
            }

            amountTendered = Round(tendered);

            if (amountTendered < amount)
            {
                throw new InvalidOperationException(
                    "The amount tendered cannot be less than the payment amount.");
            }

            changeGiven = Round(amountTendered.Value - amount);
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var invoice = await dbContext.Invoices
            .Include(candidate => candidate.Branch)
            .Include(candidate => candidate.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.InvoiceId && candidate.BranchId == branchId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                "The invoice was not found in your branch.");

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Voided)
        {
            throw new InvalidOperationException("A voided invoice cannot receive payments.");
        }

        if (invoice.PaymentStatus is (int)InvoicePaymentStatus.Paid)
        {
            throw new InvalidOperationException("This invoice is already fully paid.");
        }

        if (amount > invoice.Balance)
        {
            throw new InvalidOperationException(
                $"The amount cannot be more than the remaining balance of {Peso(invoice.Balance)}.");
        }

        var now = DateTime.UtcNow;

        var payment = new Payment
        {
            PaymentNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Receipt, branchId, cancellationToken),
            InvoiceId = invoice.Id,
            Amount = amount,
            PaymentMethod = (int)method,
            ReferenceNumber = referenceNumber,
            AmountTendered = amountTendered,
            ChangeGiven = changeGiven,
            ReceivedBy = userId,
            PaidAt = now,
            Status = PaymentPolicy.PostedStatus,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Payments.Add(payment);

        invoice.AmountPaid = Round(invoice.AmountPaid + amount);
        invoice.Balance = Round(invoice.TotalAmount - invoice.AmountPaid);
        invoice.PaymentStatus = invoice.Balance <= 0m
            ? (int)InvoicePaymentStatus.Paid
            : (int)InvoicePaymentStatus.PartiallyPaid;
        invoice.UpdatedAt = now;

        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "PaymentRecorded",
            TableName = "Payments",
            RecordId = payment.Id,
            RecordLabel = payment.PaymentNo,
            Description = $"{method.ToMethodText()} payment {payment.PaymentNo} recorded for {invoice.InvoiceNo}.",
            NewValues = $"{{" +
                $"\"InvoiceId\":{invoice.Id}," +
                $"\"Amount\":{amount}," +
                $"\"PaymentMethod\":{(int)method}," +
                $"\"InvoiceBalance\":{invoice.Balance}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new RecordPaymentResult(
            payment.Id,
            payment.PaymentNo,
            invoice.Id,
            invoice.InvoiceNo,
            payment.Amount,
            changeGiven ?? 0m,
            invoice.AmountPaid,
            invoice.Balance,
            invoice.PaymentStatus);
    }

    public async Task<ReceiptView?> GetReceiptAsync(
        int paymentId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.BillingView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var payment = await dbContext.Payments
            .AsNoTracking()
            .Include(candidate => candidate.ReceivedByUser)
            .Include(candidate => candidate.Invoice)!
                .ThenInclude(invoice => invoice!.Branch)
            .Include(candidate => candidate.Invoice)!
                .ThenInclude(invoice => invoice!.Customer)
            .Include(candidate => candidate.Invoice)!
                .ThenInclude(invoice => invoice!.Items)
            .Include(candidate => candidate.Invoice)!
                .ThenInclude(invoice => invoice!.RepairOrder)!
                    .ThenInclude(order => order!.Vehicle)
            .FirstOrDefaultAsync(candidate => candidate.Id == paymentId, cancellationToken);

        if (payment?.Invoice is not InvoiceEntity invoice)
        {
            return null;
        }

        if (!CanViewBranch(invoice.BranchId))
        {
            throw new UnauthorizedAccessException(
                "You can only view receipts for your branch.");
        }

        var vehicle = invoice.RepairOrder?.Vehicle;

        return new ReceiptView(
            payment.Id,
            invoice.Id,
            payment.PaymentNo,
            payment.PaidAt,
            payment.PaymentMethod.ToPaymentMethodText(),
            payment.Amount,
            payment.AmountTendered,
            payment.ChangeGiven,
            payment.ReferenceNumber,
            payment.ReceivedByUser?.FullName ?? "System",
            invoice.InvoiceNo,
            invoice.Customer?.Name ?? "Unknown customer",
            invoice.Customer?.CustomerNo ?? "—",
            BuildVehicleDescription(vehicle?.Make, vehicle?.Model, vehicle?.ModelYear),
            vehicle?.PlateNumber ?? "—",
            invoice.RepairOrder?.RoNumber ?? "—",
            invoice.Branch?.Name ?? "Unknown branch",
            invoice.Branch?.BranchCode ?? string.Empty,
            invoice.Branch?.Address ?? string.Empty,
            invoice.Branch?.ContactNumber ?? string.Empty,
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.Balance,
            invoice.PaymentStatus,
            invoice.PaymentStatus.ToPaymentStatusText(),
            invoice.Items
                .OrderBy(i => i.Id)
                .Select(i => new ReceiptItemView(i.Description, i.Quantity, i.UnitPrice, i.LineTotal))
                .ToList());
    }

    private bool CanViewBranch(int branchId)
    {
        if (_currentUser.HasPermission(Permissions.BranchesViewAll))
        {
            return true;
        }

        return RequireBranchId() == branchId;
    }

    private static PaymentMethod ValidateMethod(int method) =>
        Enum.IsDefined(typeof(PaymentMethod), method)
            ? (PaymentMethod)method
            : throw new InvalidOperationException("The payment method is not valid.");

    private static string? NormalizeReference(string? referenceNumber)
    {
        if (string.IsNullOrWhiteSpace(referenceNumber))
        {
            return null;
        }

        var trimmed = referenceNumber.Trim();

        if (trimmed.Length > PaymentPolicy.ReferenceNumberMaxLength)
        {
            throw new InvalidOperationException(
                $"The reference number cannot be longer than {PaymentPolicy.ReferenceNumberMaxLength} characters.");
        }

        return trimmed;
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

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private int RequireUserId() =>
        _currentUser.UserId
        ?? throw new InvalidOperationException("The current user could not be identified.");

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureRecorder()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !RecordingRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Cashier or a Branch Manager can record payments.");
        }

        _currentUser.EnsurePermission(Permissions.BillingPayment);
    }
}

internal static class PaymentMethodDisplayExtensions
{
    public static string ToMethodText(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "cash",
        PaymentMethod.GCash => "GCash",
        PaymentMethod.Card => "card",
        PaymentMethod.OnAccount => "on account",
        _ => "selected"
    };
}
