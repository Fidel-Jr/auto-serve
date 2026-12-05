using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Billing;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class RefundVoidServiceTests
{
    [Fact]
    public async Task RequestVoidAsync_CreatesPendingRequest_WhenCashierRequests()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Customer cancelled the repair.");

        var request = await db.ApprovalRequests
            .SingleAsync(candidate => candidate.ReferenceId == invoice.Id && candidate.RequestType == ApprovalRequestTypes.VoidInvoice);
        Assert.Equal(ApprovalRequestStatus.Pending, request.Status);
        Assert.Equal(seed.User.Id, request.RequestedBy);
        Assert.Equal(invoice.TotalAmount, request.Amount);

        var refundVoid = await db.RefundVoids.SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(RefundVoidAction.Void, refundVoid.ActionType);
        Assert.Equal(RefundVoidRecordType.Invoice, refundVoid.RecordType);
        Assert.Equal(invoice.Id, refundVoid.RecordId);
        Assert.Equal(request.Id, refundVoid.ApprovalRequestId);

        var savedInvoice = await db.Invoices.SingleAsync(candidate => candidate.Id == invoice.Id);
        Assert.Equal((int)InvoicePaymentStatus.Unpaid, savedInvoice.PaymentStatus);
    }

    [Fact]
    public async Task RequestVoidAsync_Rejects_WhenInvoiceAlreadyVoided()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Voided);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RequestVoidAsync(invoice.Id, "reason"));

        Assert.Contains("already voided", exception.Message);
    }

    [Fact]
    public async Task RequestVoidAsync_Rejects_WhenInvoiceHasPayment()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 300m, status: InvoicePaymentStatus.PartiallyPaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RequestVoidAsync(invoice.Id, "reason"));

        Assert.Contains("no payments can be voided", exception.Message);
    }

    [Fact]
    public async Task RequestVoidAsync_Rejects_WhenUnauthorizedRole()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.ServiceAdvisor);

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.RequestVoidAsync(invoice.Id, "reason"));

        Assert.Contains("Cashier or a Branch Manager", exception.Message);
    }

    [Fact]
    public async Task RequestVoidAsync_Rejects_WhenReasonIsEmpty()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RequestVoidAsync(invoice.Id, "   "));
    }

    [Fact]
    public async Task RequestRefundAsync_CreatesPendingRequest_WhenCashierRequests()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 1000m, status: InvoicePaymentStatus.Paid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var refundVoidId = await service.RequestRefundAsync(invoice.Id, 400m, "Customer overpaid.");

        var request = await db.ApprovalRequests
            .SingleAsync(candidate => candidate.ReferenceId == invoice.Id && candidate.RequestType == ApprovalRequestTypes.Refund);
        Assert.Equal(ApprovalRequestStatus.Pending, request.Status);
        Assert.Equal(400m, request.Amount);
        Assert.Equal(seed.User.Id, request.RequestedBy);

        var refundVoid = await db.RefundVoids.SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(RefundVoidAction.Refund, refundVoid.ActionType);
        Assert.Equal(400m, refundVoid.Amount);
        Assert.Equal(request.Id, refundVoid.ApprovalRequestId);
    }

    [Fact]
    public async Task RequestRefundAsync_Rejects_WhenAmountExceedsAmountPaid()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 300m, status: InvoicePaymentStatus.PartiallyPaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RequestRefundAsync(invoice.Id, 500m, "reason"));

        Assert.Contains("cannot be more than", exception.Message);
    }

    [Fact]
    public async Task RequestRefundAsync_Rejects_WhenNoPayment()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RequestRefundAsync(invoice.Id, 100m, "reason"));

        Assert.Contains("no payment to refund", exception.Message);
    }

    [Fact]
    public async Task ApproveVoidAsync_MarksInvoiceVoided_WhenApproverIsNotRequester()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var approver = await AddUserAsync(db, seed, "Approver", RoleNames.BranchManager);

        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        var approverService = CreateService(database, approver.Id, seed.Branch.Id, RoleNames.BranchManager);
        await approverService.ApproveAsync(refundVoidId, "Approved.");

        await using var verify = database.CreateContext();
        var savedInvoice = await verify.Invoices.SingleAsync(candidate => candidate.Id == invoice.Id);
        Assert.Equal((int)InvoicePaymentStatus.Voided, savedInvoice.PaymentStatus);

        var refundVoid = await verify.RefundVoids
            .Include(candidate => candidate.ApprovalRequest)
            .SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(ApprovalRequestStatus.Approved, refundVoid.ApprovalRequest!.Status);
        Assert.Equal(approver.Id, refundVoid.ApprovalRequest.DecidedBy);
    }

    [Fact]
    public async Task ApproveVoidAsync_AllowsBranchManagerSelfApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.BranchManager);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        await service.ApproveAsync(refundVoidId, "Approved.");

        await using var verify = database.CreateContext();
        var refundVoid = await verify.RefundVoids
            .Include(candidate => candidate.ApprovalRequest)
            .SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(ApprovalRequestStatus.Approved, refundVoid.ApprovalRequest!.Status);
        Assert.True(refundVoid.ApprovalRequest.IsSelfApproved);
        Assert.Equal(seed.User.Id, refundVoid.ApprovalRequest.DecidedBy);
    }

    [Fact]
    public async Task ApproveVoidAsync_Rejects_WhenUnauthorizedApprover()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        var unauthorizedApprover = await AddUserAsync(db, seed, "Unauthorized", RoleNames.ServiceAdvisor);
        var unauthorized = CreateService(database, unauthorizedApprover.Id, seed.Branch.Id, RoleNames.ServiceAdvisor);

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => unauthorized.ApproveAsync(refundVoidId, "Approved."));

        Assert.Contains("decide void requests", exception.Message);
    }

    [Fact]
    public async Task ApproveRefundAsync_RecordsNegativePayment_AndUpdatesInvoice()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 1000m, status: InvoicePaymentStatus.Paid);
        var approver = await AddUserAsync(db, seed, "Approver", RoleNames.BranchManager);

        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestRefundAsync(invoice.Id, 400m, "Overpaid.");

        var approverService = CreateService(database, approver.Id, seed.Branch.Id, RoleNames.BranchManager);
        await approverService.ApproveAsync(refundVoidId, "Refund approved.");

        await using var verify = database.CreateContext();
        var savedInvoice = await verify.Invoices.SingleAsync(candidate => candidate.Id == invoice.Id);
        Assert.Equal(600m, savedInvoice.AmountPaid);
        Assert.Equal(400m, savedInvoice.Balance);
        Assert.Equal((int)InvoicePaymentStatus.PartiallyPaid, savedInvoice.PaymentStatus);

        var payment = await verify.Payments.SingleAsync(candidate => candidate.InvoiceId == invoice.Id);
        Assert.Equal(-400m, payment.Amount);
        Assert.Equal(RefundVoidPolicy.PostedStatus, payment.Status);
        Assert.Equal("Refund", payment.Remarks);
        Assert.Equal(approver.Id, payment.ReceivedBy);

        var refundVoid = await verify.RefundVoids
            .Include(candidate => candidate.ApprovalRequest)
            .SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(ApprovalRequestStatus.Approved, refundVoid.ApprovalRequest!.Status);
    }

    [Fact]
    public async Task RejectAsync_SetsRejected_WhenRemarksProvided()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var approver = await AddUserAsync(db, seed, "Approver", RoleNames.BranchManager);

        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        var approverService = CreateService(database, approver.Id, seed.Branch.Id, RoleNames.BranchManager);
        await approverService.RejectAsync(refundVoidId, "Not valid.");

        var request = await db.ApprovalRequests.SingleAsync(candidate => candidate.Id == refundVoidId);
        Assert.Equal(ApprovalRequestStatus.Rejected, request.Status);
        Assert.Equal(approver.Id, request.DecidedBy);
        Assert.Equal("Not valid.", request.DecisionRemarks);

        var savedInvoice = await db.Invoices.SingleAsync(candidate => candidate.Id == invoice.Id);
        Assert.Equal((int)InvoicePaymentStatus.Unpaid, savedInvoice.PaymentStatus);
    }

    [Fact]
    public async Task RejectAsync_Rejects_WhenNoRemarks()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var approver = await AddUserAsync(db, seed, "Approver", RoleNames.BranchManager);

        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        var approverService = CreateService(database, approver.Id, seed.Branch.Id, RoleNames.BranchManager);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => approverService.RejectAsync(refundVoidId, null));

        Assert.Contains("reason for rejecting", exception.Message);
    }

    [Fact]
    public async Task CanRequestVoidAsync_ReturnsTrue_WhenEligible()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        Assert.True(await service.CanRequestVoidAsync(invoice.Id));
    }

    [Fact]
    public async Task CanRequestVoidAsync_ReturnsFalse_WhenAlreadyVoided()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Voided);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        Assert.False(await service.CanRequestVoidAsync(invoice.Id));
    }

    [Fact]
    public async Task CanRequestRefundAsync_ReturnsTrue_WhenEligible()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 500m, status: InvoicePaymentStatus.PartiallyPaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        Assert.True(await service.CanRequestRefundAsync(invoice.Id));
    }

    [Fact]
    public async Task GetMaxRefundAmountAsync_ReturnsAmountPaid()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 500m, status: InvoicePaymentStatus.PartiallyPaid);
        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);

        Assert.Equal(500m, await service.GetMaxRefundAmountAsync(invoice.Id));
    }

    [Fact]
    public async Task ApproveVoidAsync_RejectsBranchManagerFromAnotherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var other = await Seed.CreateCoreAsync(db, branchCode: "OTHER");
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m, amountPaid: 0m, status: InvoicePaymentStatus.Unpaid);
        var approver = await AddUserAsync(db, other, "Other Manager", RoleNames.BranchManager);

        var service = CreateService(database, seed.User.Id, seed.Branch.Id, RoleNames.Cashier);
        var refundVoidId = await service.RequestVoidAsync(invoice.Id, "Cancelled.");

        var otherBranchApprover = CreateService(
            database,
            approver.Id,
            other.Branch.Id,
            RoleNames.BranchManager);

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => otherBranchApprover.ApproveAsync(refundVoidId, "Approved."));

        Assert.Contains("own branch", exception.Message);
    }

    private static RefundVoidService CreateService(
        SqliteTestDatabase database,
        int userId,
        int branchId,
        string roleName) =>
        new(
            database.CreateFactory(),
            new FakeCurrentUser { UserId = userId, BranchId = branchId, RoleName = roleName },
            new FakeDocumentNumberService(),
            new StockService(database.CreateFactory(),
                new FakeCurrentUser { UserId = userId, BranchId = branchId, RoleName = roleName }));

    private static async Task<Invoice> AddInvoiceAsync(
        AppDbContext db,
        SeedData seed,
        decimal total,
        decimal amountPaid,
        InvoicePaymentStatus status)
    {
        var invoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = $"INV-{Guid.NewGuid():N}",
            RepairOrderId = seed.RepairOrder.Id,
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            LaborSubtotal = total,
            PartsSubtotal = 0m,
            DiscountAmount = 0m,
            VatRate = InvoicePolicy.VatRate,
            VatAmount = 0m,
            TotalAmount = total,
            AmountPaid = amountPaid,
            Balance = total - amountPaid,
            PaymentStatus = (int)status
        };

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    private static async Task<User> AddUserAsync(
        AppDbContext db,
        SeedData seed,
        string fullName,
        string roleName)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Name == roleName)
            ?? new Role { Name = roleName, Description = roleName, IsSystem = true };

        if (role.Id == 0)
        {
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        var user = new User
        {
            BranchId = seed.Branch.Id,
            RoleId = role.Id,
            Username = $"user-{Guid.NewGuid():N}",
            PasswordHash = "test-hash",
            FullName = fullName,
            CreatedBy = seed.User.Id,
            Status = UserStatus.Active
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}
