using AutoServe.Data;
using AutoServe.Entities.Billing;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class PaymentServiceTests
{
    [Fact]
    public async Task RecordAsync_CashPaymentCreatesReceiptAndUpdatesInvoice()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var result = await service.RecordAsync(new RecordPaymentRequest(
            invoice.Id,
            (int)PaymentMethod.Cash,
            300m,
            null,
            500m));

        Assert.Equal("OR-MAIN-0001", result.PaymentNo);
        Assert.Equal(300m, result.Amount);
        Assert.Equal(200m, result.ChangeGiven);
        Assert.Equal(300m, result.AmountPaid);
        Assert.Equal(700m, result.Balance);
        Assert.Equal((int)InvoicePaymentStatus.PartiallyPaid, result.PaymentStatus);

        await using var verify = database.CreateContext();

        var saved = await verify.Invoices.SingleAsync(candidate => candidate.Id == invoice.Id);
        Assert.Equal(300m, saved.AmountPaid);
        Assert.Equal(700m, saved.Balance);
        Assert.Equal((int)InvoicePaymentStatus.PartiallyPaid, saved.PaymentStatus);

        var payment = await verify.Payments.SingleAsync();
        Assert.Equal("OR-MAIN-0001", payment.PaymentNo);
        Assert.Equal((int)PaymentMethod.Cash, payment.PaymentMethod);
        Assert.Equal(500m, payment.AmountTendered);
        Assert.Equal(200m, payment.ChangeGiven);
        Assert.Null(payment.ReferenceNumber);
        Assert.Equal(seed.User.Id, payment.ReceivedBy);
    }

    [Fact]
    public async Task RecordAsync_FinalPaymentMarksInvoicePaidAndNumbersReceiptsPerBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.BranchManager);

        await service.RecordAsync(new RecordPaymentRequest(
            invoice.Id, (int)PaymentMethod.Cash, 200m, null, 200m));

        var result = await service.RecordAsync(new RecordPaymentRequest(
            invoice.Id, (int)PaymentMethod.GCash, 800m, "GC-998877", null));

        Assert.Equal("OR-MAIN-0002", result.PaymentNo);
        Assert.Equal(1000m, result.AmountPaid);
        Assert.Equal(0m, result.Balance);
        Assert.Equal((int)InvoicePaymentStatus.Paid, result.PaymentStatus);

        await using var verify = database.CreateContext();
        Assert.Equal(2, await verify.Payments.CountAsync());
        Assert.Equal(
            (int)InvoicePaymentStatus.Paid,
            await verify.Invoices
                .Where(candidate => candidate.Id == invoice.Id)
                .Select(candidate => candidate.PaymentStatus)
                .SingleAsync());
    }

    [Fact]
    public async Task RecordAsync_RejectsAmountAboveRemainingBalance()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 1200m, null, 1200m)));

        Assert.Contains("remaining balance", exception.Message);

        await using var verify = database.CreateContext();
        Assert.Equal(0, await verify.Payments.CountAsync());
        Assert.Equal(
            1000m,
            await verify.Invoices
                .Where(candidate => candidate.Id == invoice.Id)
                .Select(candidate => candidate.Balance)
                .SingleAsync());
    }

    [Fact]
    public async Task RecordAsync_RequiresReferenceForGcashAndCard()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var gcash = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.GCash, 100m, "  ", null)));
        Assert.Contains("reference number is required", gcash.Message);

        var card = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Card, 100m, null, null)));
        Assert.Contains("reference number is required", card.Message);

        var result = await service.RecordAsync(new RecordPaymentRequest(
            invoice.Id, (int)PaymentMethod.Card, 100m, "CARD-4455", null));

        Assert.Equal("CARD-4455", (await GetPaymentAsync(database, result.PaymentId)).ReferenceNumber);
    }

    [Fact]
    public async Task RecordAsync_CashRequiresTenderedAmount()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 100m, null, null)));
        Assert.Contains("amount tendered is required", missing.Message);

        var shortPaid = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 100m, null, 50m)));
        Assert.Contains("cannot be less than", shortPaid.Message);
    }

    [Fact]
    public async Task RecordAsync_IsLimitedToCashierAndBranchManager()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);

        var advisor = CreateService(database, seed, RoleNames.ServiceAdvisor);
        var advisorError = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => advisor.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 100m, null, 100m)));
        Assert.Contains("Cashier or a Branch Manager", advisorError.Message);

        var owner = CreateService(database, seed, RoleNames.Administrator);
        var ownerError = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => owner.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 100m, null, 100m)));
        Assert.Contains("Cashier or a Branch Manager", ownerError.Message);

        var cashier = CreateService(database, seed, RoleNames.Cashier);
        var result = await cashier.RecordAsync(new RecordPaymentRequest(
            invoice.Id, (int)PaymentMethod.Cash, 100m, null, 100m));

        Assert.True(result.PaymentId > 0);
    }

    [Fact]
    public async Task RecordAsync_RejectsInvoiceFromAnotherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);

        var accountant = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id + 999,
            RoleName = RoleNames.Cashier
        };

        var service = new PaymentService(
            database.CreateFactory(),
            accountant,
            new DocumentNumberService(database.CreateFactory()));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RecordAsync(new RecordPaymentRequest(
                invoice.Id, (int)PaymentMethod.Cash, 100m, null, 100m)));

        Assert.Contains("not found in your branch", exception.Message);
    }

    [Fact]
    public async Task GetReceiptAsync_ReturnsPrintableReceiptAndScopesBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var invoice = await AddInvoiceAsync(db, seed, total: 1000m);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var result = await service.RecordAsync(new RecordPaymentRequest(
            invoice.Id, (int)PaymentMethod.GCash, 400m, "GC-1234", null));

        var receipt = await service.GetReceiptAsync(result.PaymentId);

        Assert.NotNull(receipt);
        Assert.Equal("OR-MAIN-0001", receipt!.ReceiptNo);
        Assert.Equal(invoice.Id, receipt.InvoiceId);
        Assert.Equal("INV-MAIN-0001", receipt.InvoiceNo);
        Assert.Equal("GCash", receipt.PaymentMethodText);
        Assert.Equal(400m, receipt.Amount);
        Assert.Equal("GC-1234", receipt.ReferenceNumber);
        Assert.Equal(600m, receipt.Balance);
        Assert.Equal(seed.Customer.Name, receipt.CustomerName);

        var otherBranch = new FakeCurrentUser(Permissions.BranchesViewAll)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id + 999,
            RoleName = RoleNames.Cashier
        };

        var otherService = new PaymentService(
            database.CreateFactory(),
            otherBranch,
            new DocumentNumberService(database.CreateFactory()));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => otherService.GetReceiptAsync(result.PaymentId));
    }

    private static PaymentService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string roleName) =>
        new(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = roleName
            },
            new DocumentNumberService(database.CreateFactory()));

    private static async Task<Payment> GetPaymentAsync(
        SqliteTestDatabase database,
        int paymentId)
    {
        await using var db = database.CreateContext();
        return await db.Payments.SingleAsync(candidate => candidate.Id == paymentId);
    }

    private static async Task<Invoice> AddInvoiceAsync(
        AppDbContext db,
        SeedData seed,
        decimal total)
    {
        var invoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = "INV-MAIN-0001",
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
            AmountPaid = 0m,
            Balance = total,
            PaymentStatus = (int)InvoicePaymentStatus.Unpaid
        };

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }
}
