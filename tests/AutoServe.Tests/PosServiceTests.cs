using AutoServe.Data;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Part;
using AutoServe.Services.Approvals;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Services.PointOfSale;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class PosServiceTests
{
    [Fact]
    public async Task CompleteSale_PostsTransactionMovementItemsPaymentAndReceipt()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var partA = await AddPartAsync(db, seed.Branch.Id, "PART-AAAA", 100m, 10);
        var partB = await AddPartAsync(db, seed.Branch.Id, "PART-BBBB", 50m, 4);

        var service = CreateService(database, seed);

        var result = await service.CompleteSaleAsync(new CreatePosSaleRequest(
            new[]
            {
                new PosSaleLineInput(partA.Id, 2, null),
                new PosSaleLineInput(partB.Id, 1, null)
            },
            null,
            (int)PaymentMethod.Cash,
            300m,
            null,
            0m,
            null));

        Assert.Equal("POS-MAIN-0001", result.PosNumber);
        Assert.Equal(250m, result.Subtotal);
        Assert.Equal(0m, result.DiscountAmount);
        Assert.Equal(30m, result.VatAmount);
        Assert.Equal(280m, result.TotalAmount);
        Assert.Equal(300m, result.AmountTendered);
        Assert.Equal(20m, result.ChangeAmount);
        Assert.Equal("OR-MAIN-0001", result.PaymentNo);
        Assert.Equal(2, result.Items.Count);

        await using var verify = database.CreateContext();

        var transaction = await verify.PosTransactions
            .Include(t => t.Items).ThenInclude(i => i.Part)
            .SingleAsync(candidate => candidate.Id == result.Id);

        Assert.Equal("POS-MAIN-0001", transaction.PosNumber);
        Assert.Equal(seed.Branch.Id, transaction.BranchId);
        Assert.Equal(seed.User.Id, transaction.CashierId);
        Assert.Equal(250m, transaction.Subtotal);
        Assert.Equal(30m, transaction.VatAmount);
        Assert.Equal(280m, transaction.TotalAmount);
        Assert.Equal(2, transaction.Items.Count);

        var movementA = await verify.StockMovements.SingleAsync(candidate =>
            candidate.ReferenceType == (int)StockReferenceType.PosSale &&
            candidate.ReferenceId == transaction.Id &&
            candidate.PartId == partA.Id);
        Assert.Equal(-2, movementA.QuantityChange);
        Assert.Equal(8, movementA.QuantityAfter);

        var movementB = await verify.StockMovements.SingleAsync(candidate =>
            candidate.ReferenceType == (int)StockReferenceType.PosSale &&
            candidate.ReferenceId == transaction.Id &&
            candidate.PartId == partB.Id);
        Assert.Equal(-1, movementB.QuantityChange);
        Assert.Equal(3, movementB.QuantityAfter);

        var itemA = transaction.Items.Single(candidate => candidate.PartId == partA.Id);
        Assert.Equal(movementA.Id, itemA.StockMovementId);
        var itemB = transaction.Items.Single(candidate => candidate.PartId == partB.Id);
        Assert.Equal(movementB.Id, itemB.StockMovementId);

        var invoice = await verify.Invoices.SingleAsync(candidate =>
            candidate.PosTransactionId == transaction.Id);
        Assert.Equal((int)InvoicePolicy.BillingTypePosSale, invoice.BillingType);
        Assert.Equal(280m, invoice.TotalAmount);
        Assert.Equal((int)InvoicePaymentStatus.Paid, invoice.PaymentStatus);

        var payment = await verify.Payments.SingleAsync();
        Assert.Equal("OR-MAIN-0001", payment.PaymentNo);
        Assert.Equal(invoice.Id, payment.InvoiceId);
        Assert.Equal(280m, payment.Amount);
        Assert.Equal(seed.User.Id, payment.ReceivedBy);

        var stockA = await verify.PartStocks.SingleAsync(candidate =>
            candidate.PartId == partA.Id && candidate.BranchId == seed.Branch.Id);
        Assert.Equal(8, stockA.QuantityOnHand);
        var stockB = await verify.PartStocks.SingleAsync(candidate =>
            candidate.PartId == partB.Id && candidate.BranchId == seed.Branch.Id);
        Assert.Equal(3, stockB.QuantityOnHand);
    }

    [Fact]
    public async Task CompleteSale_QuantityAboveOnHand_IsRejected()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, seed.Branch.Id, "PART-STOCK", 100m, 2);

        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteSaleAsync(new CreatePosSaleRequest(
                new[] { new PosSaleLineInput(part.Id, 5, null) },
                null,
                (int)PaymentMethod.Cash,
                1000m,
                null,
                0m,
                null)));

        Assert.Contains("Insufficient stock", exception.Message);

        await using var verify = database.CreateContext();
        Assert.Empty(await verify.PosTransactions.ToListAsync());
        Assert.Empty(await verify.StockMovements.ToListAsync());
        Assert.Equal(2, (await verify.PartStocks.SingleAsync()).QuantityOnHand);
    }

    [Fact]
    public async Task CompleteSale_DiscountAboveTenPercent_RequiresBranchManagerApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, seed.Branch.Id, "PART-DISC", 100m, 10);

        var service = CreateService(database, seed);

        // No approval requested.
        var noApproval = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteSaleAsync(new CreatePosSaleRequest(
                new[] { new PosSaleLineInput(part.Id, 1, null) },
                null,
                (int)PaymentMethod.Cash,
                200m,
                null,
                15m,
                null)));

        Assert.Contains("Branch Manager approval", noApproval.Message);

        // Request created but not approved yet.
        var approvalId = await service.RequestDiscountApprovalAsync(
            15m, "Above ten percent discount");
        Assert.NotNull(approvalId);

        var pending = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteSaleAsync(new CreatePosSaleRequest(
                new[] { new PosSaleLineInput(part.Id, 1, null) },
                null,
                (int)PaymentMethod.Cash,
                200m,
                null,
                15m,
                approvalId)));

        Assert.Contains("Branch Manager", pending.Message);

        // Approved by the Branch Manager.
        var approver = await AddApproverAsync(db, seed, RoleNames.BranchManager);
        var approval = await db.ApprovalRequests
            .Include(a => a.DecidedByUser).ThenInclude(u => u!.Role)
            .SingleAsync(candidate => candidate.Id == approvalId);
        approval.Status = ApprovalRequestStatus.Approved;
        approval.DecidedBy = approver.Id;
        approval.DecidedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var result = await service.CompleteSaleAsync(new CreatePosSaleRequest(
            new[] { new PosSaleLineInput(part.Id, 1, null) },
            null,
            (int)Entities.Billing.PaymentMethod.Cash,
            200m,
            null,
            15m,
            approvalId));

        Assert.Equal("POS-MAIN-0001", result.PosNumber);
        Assert.Equal(100m, result.Subtotal);
        Assert.Equal(15m, result.DiscountAmount);
        Assert.Equal(10.2m, result.VatAmount);
        Assert.Equal(95.2m, result.TotalAmount);

        await using var verify = database.CreateContext();
        var decided = await verify.ApprovalRequests.SingleAsync(candidate => candidate.Id == approvalId);
        Assert.Equal(result.Id, decided.ReferenceId);
    }

    [Fact]
    public async Task RequestDiscountApproval_CreatesPendingRequestAndDeduplicates()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var service = CreateService(database, seed);

        var first = await service.RequestDiscountApprovalAsync(25m, "Large discount");
        var second = await service.RequestDiscountApprovalAsync(25m, "Large discount");
        Assert.Equal(first, second);

        var different = await service.RequestDiscountApprovalAsync(40m, "Larger discount");
        Assert.NotEqual(first, different);

        await using var verify = database.CreateContext();
        Assert.Equal(2, await verify.ApprovalRequests
            .CountAsync(candidate => candidate.RequestType == ApprovalRequestTypes.POSDiscount));
    }

    [Fact]
    public async Task SearchParts_ReturnsCurrentBranchOnly()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var otherBranch = new Branch
        {
            BranchCode = "OTHR",
            Name = "Other branch",
            Address = "2 Test Street",
            ContactNumber = "555-0101",
            Status = BranchStatus.Active
        };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var ownPart = await AddPartAsync(db, seed.Branch.Id, "PART-OWN", 100m, 5);
        await AddPartAsync(db, otherBranch.Id, "PART-OTH", 100m, 5);

        var service = CreateService(database, seed);

        var results = await service.SearchPartsAsync("PART", 1, 25);

        Assert.Single(results);
        Assert.Equal(ownPart.Id, results[0].Id);
        Assert.Equal(5, results[0].QuantityOnHand);
    }

    private static PosService CreateService(
        SqliteTestDatabase database,
        SeedData seed) =>
        new(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.Cashier
            },
            new DocumentNumberService(database.CreateFactory()),
            new StockService(
                database.CreateFactory(),
                new FakeCurrentUser
                {
                    UserId = seed.User.Id,
                    BranchId = seed.Branch.Id,
                    RoleName = RoleNames.Cashier
                }));

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        int branchId,
        string partNo,
        decimal sellingPrice,
        int quantityOnHand)
    {
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = partNo,
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = $"Test part {token}",
            Description = "Test part",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = sellingPrice - 10m,
            SellingPrice = sellingPrice,
            Status = PartStatus.Active
        };
        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.Add(new PartStock
        {
            PartId = part.Id,
            BranchId = branchId,
            QuantityOnHand = quantityOnHand,
            ReorderLevel = 2
        });
        await db.SaveChangesAsync();

        return part;
    }

    private static async Task<User> AddApproverAsync(
        AppDbContext db,
        SeedData seed,
        string roleName)
    {
        var role = new Role
        {
            Name = roleName,
            Description = "Test role",
            IsSystem = true
        };
        db.Roles.Add(role);
        await db.SaveChangesAsync();

        var approver = new User
        {
            BranchId = seed.Branch.Id,
            RoleId = role.Id,
            Username = $"approver-{Guid.NewGuid():N}",
            PasswordHash = "test-hash",
            FullName = "Test Approver",
            CreatedBy = seed.User.Id,
            Status = UserStatus.Active
        };
        db.Users.Add(approver);
        await db.SaveChangesAsync();

        return approver;
    }

    [Fact]
    public async Task CompleteSale_OnAccount_CreatesUnpaidInvoiceWithDueDate_AndEnforcesCreditLimit()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        seed.Customer.AllowAccount = true;
        seed.Customer.PaymentTermsDays = 30;
        seed.Customer.CreditLimit = 500m;
        await db.SaveChangesAsync();

        var part = await AddPartAsync(db, seed.Branch.Id, "PART-ACCT", 200m, 10);
        var service = CreateService(database, seed);

        // First sale: 200 + 12% VAT = 224 (within 500 limit)
        var first = await service.CompleteSaleAsync(new CreatePosSaleRequest(
            new[] { new PosSaleLineInput(part.Id, 1, null) },
            seed.Customer.Id,
            (int)Entities.Billing.PaymentMethod.OnAccount,
            null,
            null,
            0m,
            null));

        Assert.Equal(0, first.PaymentId);
        Assert.Equal($"/invoices/{first.InvoiceId}", first.ReceiptUrl);

        await using (var verify = database.CreateContext())
        {
            var inv = await verify.Invoices.SingleAsync(i => i.Id == first.InvoiceId);
            Assert.Equal((int)Entities.Billing.InvoicePaymentStatus.Unpaid, inv.PaymentStatus);
            Assert.Equal(224m, inv.Balance);
            Assert.Equal(0m, inv.AmountPaid);
            Assert.Equal(inv.InvoiceDate.AddDays(30), inv.DueDate);
            Assert.Empty(await verify.Payments.Where(p => p.InvoiceId == inv.Id).ToListAsync());
        }

        // Second sale: 400 + 12% VAT = 448 -> projected 672 > 500 limit -> blocked
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CompleteSaleAsync(new CreatePosSaleRequest(
                new[] { new PosSaleLineInput(part.Id, 2, null) },
                seed.Customer.Id,
                (int)Entities.Billing.PaymentMethod.OnAccount,
                null,
                null,
                0m,
                null)));
    }

    [Fact]
    public async Task CompleteSale_OnAccount_OverrideCreditLimit_RequiresManagePermissionAndAudits()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        seed.Customer.AllowAccount = true;
        seed.Customer.PaymentTermsDays = 15;
        seed.Customer.CreditLimit = 100m;
        await db.SaveChangesAsync();

        var part = await AddPartAsync(db, seed.Branch.Id, "PART-OVR", 200m, 10);

        // Cashier without CompanyAccountsManage cannot override
        var cashierService = new PosService(
            database.CreateFactory(),
            new FakeCurrentUser(Services.Auth.Permissions.CompanyAccountsManage)
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.Cashier
            },
            new Services.Documents.DocumentNumberService(database.CreateFactory()),
            new Services.Parts.StockService(database.CreateFactory(), new FakeCurrentUser()));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            cashierService.CompleteSaleAsync(new CreatePosSaleRequest(
                new[] { new PosSaleLineInput(part.Id, 1, null) },
                seed.Customer.Id,
                (int)Entities.Billing.PaymentMethod.OnAccount,
                null,
                null,
                0m,
                null,
                OverrideCreditLimit: true)));

        // Branch Manager (with CompanyAccountsManage) can override and logs CreditLimitOverride
        var managerService = CreateService(database, seed);
        var result = await managerService.CompleteSaleAsync(new CreatePosSaleRequest(
            new[] { new PosSaleLineInput(part.Id, 1, null) },
            seed.Customer.Id,
            (int)Entities.Billing.PaymentMethod.OnAccount,
            null,
            null,
            0m,
            null,
            OverrideCreditLimit: true));

        Assert.True(result.InvoiceId > 0);
        await using var verify = database.CreateContext();
        Assert.True(await verify.AuditLogs.AnyAsync(a => a.Action == "CreditLimitOverride"));
    }
}
