using AutoServe.Data;
using AutoServe.Entities.Billing;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class InvoiceServiceTests
{
    [Fact]
    public async Task CreateFromRepairOrderAsync_BillsApprovedLinesAndSetsInvoiced()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await CreateCompletedOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.Cashier);

        var invoiceId = await service.CreateFromRepairOrderAsync(seed.RepairOrder.Id);

        await using var verify = database.CreateContext();

        var invoice = await verify.Invoices
            .Include(candidate => candidate.Items)
            .SingleAsync(candidate => candidate.Id == invoiceId);

        Assert.Equal("INV-MAIN-0001", invoice.InvoiceNo);
        Assert.Equal(seed.Branch.Id, invoice.BranchId);
        Assert.Equal(seed.RepairOrder.Id, invoice.RepairOrderId);
        Assert.Equal(seed.Customer.Id, invoice.CustomerId);
        Assert.Equal((int)InvoicePaymentStatus.Unpaid, invoice.PaymentStatus);

        Assert.Equal(900m, invoice.LaborSubtotal);
        Assert.Equal(2400m, invoice.PartsSubtotal);
        Assert.Equal(224m, invoice.DiscountAmount);
        Assert.Equal("Loyal customer", invoice.DiscountReason);
        Assert.Equal(12m, invoice.VatRate);
        Assert.Equal(369.12m, invoice.VatAmount);
        Assert.Equal(3445.12m, invoice.TotalAmount);
        Assert.Equal(3445.12m, invoice.Balance);

        Assert.Equal(2, invoice.Items.Count);
        Assert.Single(invoice.Items, item => item.ItemType == InvoicePolicy.LaborItemType);
        Assert.Single(invoice.Items, item => item.ItemType == InvoicePolicy.PartsItemType);
        Assert.DoesNotContain(invoice.Items, item => item.Description == "Declined flushing");

        var partItem = invoice.Items.Single(item => item.ItemType == InvoicePolicy.PartsItemType);
        Assert.Equal(1m, partItem.Quantity);
        Assert.Equal(2400m, partItem.UnitPrice);
        Assert.Equal(2400m, partItem.LineTotal);

        var order = await verify.RepairOrders.SingleAsync(candidate => candidate.Id == seed.RepairOrder.Id);
        Assert.Equal((int)RepairOrderStatus.Invoiced, order.Status);

        var history = await verify.RepairOrderStatusHistory.SingleAsync();
        Assert.Equal((int)RepairOrderStatus.Completed, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.Invoiced, history.ToStatus);
    }

    [Fact]
    public async Task CreateFromRepairOrderAsync_RejectsSecondInvoiceForSameOrder()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await CreateCompletedOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.Cashier);

        await service.CreateFromRepairOrderAsync(seed.RepairOrder.Id);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateFromRepairOrderAsync(seed.RepairOrder.Id));

        Assert.Contains("only a completed repair order", exception.Message.ToLowerInvariant());

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Invoices.CountAsync());
    }

    [Fact]
    public async Task CreateFromRepairOrderAsync_RejectsOrderThatIsNotCompleted()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        await Seed.AddLaborLineAsync(
            db, seed, estimate.Estimate, hours: 1m, laborRate: 500m,
            status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, seed, RoleNames.Cashier);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateFromRepairOrderAsync(seed.RepairOrder.Id));

        Assert.Contains("Only a completed repair order", exception.Message);
    }

    [Fact]
    public async Task CreateFromRepairOrderAsync_IsLimitedToCashierAndBranchManager()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var advisorSeed = await CreateCompletedOrderAsync(database, db);
        var advisor = CreateService(database, advisorSeed, RoleNames.ServiceAdvisor);

        var denied = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => advisor.CreateFromRepairOrderAsync(advisorSeed.RepairOrder.Id));
        Assert.Contains("Cashier or a Branch Manager", denied.Message);

        var managerSeed = await CreateCompletedOrderAsync(database, db, branchCode: "BR2");
        var manager = CreateService(database, managerSeed, RoleNames.BranchManager);

        var invoiceId = await manager.CreateFromRepairOrderAsync(managerSeed.RepairOrder.Id);
        Assert.True(invoiceId > 0);
    }

    [Fact]
    public async Task CreateFromRepairOrderAsync_NumbersInvoicesPerBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var mainSeed = await CreateCompletedOrderAsync(database, db);
        var cebuSeed = await CreateCompletedOrderAsync(database, db, branchCode: "CEB");

        var mainId = await CreateService(database, mainSeed, RoleNames.Cashier)
            .CreateFromRepairOrderAsync(mainSeed.RepairOrder.Id);
        var cebuId = await CreateService(database, cebuSeed, RoleNames.Cashier)
            .CreateFromRepairOrderAsync(cebuSeed.RepairOrder.Id);

        await using var verify = database.CreateContext();

        Assert.Equal(
            "INV-MAIN-0001",
            await verify.Invoices.Where(invoice => invoice.Id == mainId)
                .Select(invoice => invoice.InvoiceNo)
                .SingleAsync());
        Assert.Equal(
            "INV-CEB-0001",
            await verify.Invoices.Where(invoice => invoice.Id == cebuId)
                .Select(invoice => invoice.InvoiceNo)
                .SingleAsync());
    }

    [Fact]
    public async Task GetPageAsync_SearchesAndScopesToTheUserBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await CreateCompletedOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.Cashier);
        await service.CreateFromRepairOrderAsync(seed.RepairOrder.Id);

        var page = await service.GetPageAsync(new InvoiceListFilter(
            null, null, seed.RepairOrder.RoNumber, 1, 10));

        var row = Assert.Single(page.Items);
        Assert.Equal("INV-MAIN-0001", row.InvoiceNo);
        Assert.Equal(seed.RepairOrder.RoNumber, row.RoNumber);

        var noMatch = await service.GetPageAsync(new InvoiceListFilter(
            null, null, "nothing-matches", 1, 10));
        Assert.Empty(noMatch.Items);

        var otherBranchUser = new FakeCurrentUser(Permissions.BranchesViewAll)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id + 999,
            RoleName = RoleNames.Cashier
        };
        var otherBranchService = new InvoiceService(
            database.CreateFactory(),
            otherBranchUser,
            new DocumentNumberService(database.CreateFactory()));

        var scoped = await otherBranchService.GetPageAsync(new InvoiceListFilter(
            null, null, null, 1, 10));
        Assert.Empty(scoped.Items);
    }

    [Fact]
    public async Task GetDetailAsync_ReturnsTotalsAndRejectsOtherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await CreateCompletedOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.Cashier);
        var invoiceId = await service.CreateFromRepairOrderAsync(seed.RepairOrder.Id);

        var detail = await service.GetDetailAsync(invoiceId);

        Assert.NotNull(detail);
        Assert.Equal("INV-MAIN-0001", detail!.InvoiceNo);
        Assert.Equal(900m, detail.LaborSubtotal);
        Assert.Equal(2400m, detail.PartsSubtotal);
        Assert.Equal(3076m, detail.NetAmount);
        Assert.Equal(3445.12m, detail.TotalAmount);
        Assert.Single(detail.LaborItems);
        Assert.Single(detail.PartItems);
        Assert.Empty(detail.Payments);

        var otherBranchUser = new FakeCurrentUser(Permissions.BranchesViewAll)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id + 999,
            RoleName = RoleNames.Cashier
        };
        var otherBranchService = new InvoiceService(
            database.CreateFactory(),
            otherBranchUser,
            new DocumentNumberService(database.CreateFactory()));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => otherBranchService.GetDetailAsync(invoiceId));
    }

    [Fact]
    public async Task GetStatsAsync_CountsReadyAndUnpaidInvoices()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var ready = await CreateCompletedOrderAsync(database, db);
        var invoiced = await AddCompletedOrderInBranchAsync(db, ready);

        var service = CreateService(database, ready, RoleNames.Cashier);
        await service.CreateFromRepairOrderAsync(invoiced.Id);

        var stats = await service.GetStatsAsync(null);

        Assert.Equal(1, stats.ReadyToInvoice);
        Assert.Equal(1, stats.UnpaidCount);
        Assert.Equal(3445.12m, stats.UnpaidBalance);
        Assert.Equal(1, stats.StatusCounts[(int)InvoicePaymentStatus.Unpaid]);
    }

    private static InvoiceService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string roleName,
        int? userId = null) =>
        new(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = userId ?? seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = roleName
            },
            new DocumentNumberService(database.CreateFactory()));

    private static async Task<SeedData> CreateCompletedOrderAsync(
        SqliteTestDatabase database,
        AppDbContext db,
        string branchCode = "MAIN")
    {
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.Completed,
            branchCode: branchCode);

        var estimate = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Approved,
            laborSubtotal: 900m,
            partsSubtotal: 2400m,
            discount: 224m,
            vatRate: 12m,
            vatAmount: 369.12m,
            total: 3445.12m);

        estimate.Estimate.DiscountReason = "Loyal customer";
        await db.SaveChangesAsync();

        await Seed.AddLaborLineAsync(
            db,
            seed,
            estimate.Estimate,
            hours: 1.5m,
            laborRate: 600m,
            lineTotal: 900m,
            description: "Brake pad replacement (front)",
            status: (int)RepairOrderLineStatus.Approved);

        var partLine = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 2,
            unitPrice: 2400m,
            lineTotal: 4800m,
            description: "Brake pads, front set",
            status: (int)RepairOrderLineStatus.Approved);

        partLine.QuantityIssued = 2;
        partLine.QuantityUsed = 1;
        partLine.UpdatedAt = DateTime.UtcNow;

        await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 1,
            unitPrice: 500m,
            lineTotal: 500m,
            description: "Declined flushing",
            status: (int)RepairOrderLineStatus.Declined);

        await db.SaveChangesAsync();
        return seed;
    }

    private static async Task<RepairOrder> AddCompletedOrderInBranchAsync(
        AppDbContext db,
        SeedData seed)
    {
        var token = Guid.NewGuid().ToString("N");

        var order = new RepairOrder
        {
            BranchId = seed.Branch.Id,
            RoNumber = $"RO-{token[..6].ToUpperInvariant()}",
            CustomerId = seed.Customer.Id,
            VehicleId = seed.Vehicle.Id,
            CreatedBy = seed.User.Id,
            Complaint = "Second test complaint",
            RequestedService = "Second test service",
            MileageIn = 12500,
            Status = (int)RepairOrderStatus.Completed,
            CompletedAt = DateTime.UtcNow
        };
        db.RepairOrders.Add(order);
        await db.SaveChangesAsync();

        var estimate = new Estimate
        {
            EstimateNo = $"EST-{token[..8].ToUpperInvariant()}",
            RepairOrderId = order.Id,
            VersionNo = 1,
            PreparedBy = seed.User.Id,
            Status = (int)EstimateStatus.Approved,
            LaborSubtotal = 900m,
            PartsSubtotal = 2400m,
            DiscountAmount = 224m,
            DiscountReason = "Loyal customer",
            VatRate = 12m,
            VatAmount = 369.12m,
            TotalAmount = 3445.12m
        };
        db.Estimates.Add(estimate);
        await db.SaveChangesAsync();

        var labor = new RepairOrderLabor
        {
            RepairOrderId = order.Id,
            EstimateId = estimate.Id,
            Description = "Wheel alignment",
            IsCustom = true,
            EstimatedHours = 1.5m,
            LaborRate = 600m,
            LineTotal = 900m,
            Status = (int)RepairOrderLineStatus.Approved,
            EncodedBy = seed.User.Id
        };
        db.RepairOrderLabor.Add(labor);

        var part = new RepairOrderPart
        {
            RepairOrderId = order.Id,
            EstimateId = estimate.Id,
            Description = "Brake pads, front set",
            IsSpecialOrder = true,
            Quantity = 2,
            QuantityIssued = 2,
            QuantityUsed = 1,
            UnitPrice = 2400m,
            LineTotal = 4800m,
            Status = (int)RepairOrderLineStatus.Approved,
            EncodedBy = seed.User.Id
        };
        db.RepairOrderParts.Add(part);

        await db.SaveChangesAsync();
        return order;
    }
}
