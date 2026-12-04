using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class PurchaseOrderServiceTests
{
    [Fact]
    public async Task CreateAsync_AssignsBranchScopedNumberAndPendingApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var supplier = await AddSupplierAsync(db);
        var part = await AddPartAsync(db, supplier.Id, seed.Branch.Id, quantityOnHand: 5);
        var line = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 4, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, seed, RoleNames.InventoryStaff);

        var orderId = await service.CreateAsync(new PurchaseOrderCreateRequest(
            supplier.Id, part.Id, line.Id, QuantityOrdered: 2, UnitCost: 150m,
            ExpectedDate: null, Notes: "Need this urgently"));

        var order = await db.PurchaseOrders
            .Include(candidate => candidate.Items)
            .SingleAsync(candidate => candidate.Id == orderId);

        Assert.Equal("PO-MAIN-0001", order.PoNumber);
        Assert.Equal((int)PurchaseOrderStatus.PendingApproval, order.Status);
        Assert.Equal(seed.Branch.Id, order.BranchId);
        Assert.Equal(line.Id, order.Items.Single().RepairOrderPartId);
        Assert.Equal(2, order.Items.Single().QuantityOrdered);
        Assert.Equal(300m, order.TotalCost);

        var approval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
            request.ReferenceId == orderId);

        Assert.Equal(ApprovalRequestStatus.Pending, approval.Status);
        Assert.Equal((int)ApprovalReferenceTypes.PurchaseOrder, approval.ReferenceType);
    }

    [Fact]
    public async Task ApproveAsync_MarksApprovedAndRecordsDecision()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, _) = await CreateOrderAsync(database, db);
        var approver = await AddApproverAsync(db, seed);
        var service = CreateService(database, seed, RoleNames.Administrator, approver.Id);

        await service.ApproveAsync(orderId, "Approved by owner");

        var order = await db.PurchaseOrders.SingleAsync(candidate => candidate.Id == orderId);
        Assert.Equal((int)PurchaseOrderStatus.Approved, order.Status);
        Assert.NotNull(order.ApprovedAt);
        Assert.Equal(approver.Id, order.ApprovedBy);

        var approval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
            request.ReferenceId == orderId);
        Assert.Equal(ApprovalRequestStatus.Approved, approval.Status);
        Assert.Equal(approver.Id, approval.DecidedBy);
        Assert.Equal("Approved by owner", approval.DecisionRemarks);
    }

    [Fact]
    public async Task ApproveAsync_RequesterCannotDecideOwnRequest()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, _) = await CreateOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.Administrator);

        var approve = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ApproveAsync(orderId, null));
        Assert.Contains("cannot approve your own", approve.Message);

        var reject = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.RejectAsync(orderId, "Too expensive"));
        Assert.Contains("cannot reject your own", reject.Message);

        var order = await db.PurchaseOrders.SingleAsync(candidate => candidate.Id == orderId);
        Assert.Equal((int)PurchaseOrderStatus.PendingApproval, order.Status);

        var approval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
            request.ReferenceId == orderId);
        Assert.Equal(ApprovalRequestStatus.Pending, approval.Status);
    }

    [Fact]
    public async Task RejectAsync_RequiresReasonAndStoresIt()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, _) = await CreateOrderAsync(database, db);
        var approver = await AddApproverAsync(db, seed);
        var service = CreateService(database, seed, "Owner", approver.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RejectAsync(orderId, "   "));

        await service.RejectAsync(orderId, "Too expensive");

        var order = await db.PurchaseOrders.SingleAsync(candidate => candidate.Id == orderId);
        Assert.Equal((int)PurchaseOrderStatus.Rejected, order.Status);

        var approval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.PurchaseOrder &&
            request.ReferenceId == orderId);
        Assert.Equal(ApprovalRequestStatus.Rejected, approval.Status);
        Assert.Equal("Too expensive", approval.DecisionRemarks);
    }

    [Fact]
    public async Task ReceiveAsync_AddsStockAndFlagsRepairOrderLinePartsArrived()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, lineId) = await CreateOrderAsync(database, db);
        var owner = await AddApproverAsync(db, seed);
        var approver = CreateService(database, seed, RoleNames.Administrator, owner.Id);
        var inventory = CreateService(database, seed, RoleNames.InventoryStaff);

        await approver.ApproveAsync(orderId, null);
        await inventory.MarkOrderedAsync(orderId);

        int itemId;
        int partId;
        int branchId;

        await using (var before = database.CreateContext())
        {
            var order = await before.PurchaseOrders
                .Include(candidate => candidate.Items)
                .SingleAsync(candidate => candidate.Id == orderId);
            var item = order.Items.Single();
            itemId = item.Id;
            partId = item.PartId!.Value;
            branchId = order.BranchId;
        }

        await inventory.ReceiveAsync(
            orderId,
            new[] { new ReceivePurchaseOrderItem(itemId, 2) });

        await using var verify = database.CreateContext();

        var stock = await verify.PartStocks.SingleAsync(candidate =>
            candidate.PartId == partId && candidate.BranchId == branchId);
        Assert.Equal(7, stock.QuantityOnHand);

        var movement = await verify.StockMovements.SingleAsync(candidate =>
            candidate.ReferenceType == (int)StockReferenceType.PurchaseOrderItem &&
            candidate.ReferenceId == itemId);
        Assert.Equal((int)MovementType.StockIn, movement.MovementType);
        Assert.Equal(2, movement.QuantityChange);

        var line = await verify.RepairOrderParts.SingleAsync(candidate => candidate.Id == lineId);
        Assert.NotNull(line.PartsArrivedAt);

        var refreshed = await verify.PurchaseOrders.SingleAsync(candidate => candidate.Id == orderId);
        Assert.Equal((int)PurchaseOrderStatus.Received, refreshed.Status);
        Assert.NotNull(refreshed.ReceivedDate);
    }

    [Fact]
    public async Task ReceiveAsync_PartialThenFullUpdatesStatus()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, _) = await CreateOrderAsync(database, db, quantityOrdered: 3);
        var owner = await AddApproverAsync(db, seed);
        var approver = CreateService(database, seed, RoleNames.Administrator, owner.Id);
        var inventory = CreateService(database, seed, RoleNames.InventoryStaff);

        await approver.ApproveAsync(orderId, null);
        await inventory.MarkOrderedAsync(orderId);

        int itemId;

        await using (var before = database.CreateContext())
        {
            itemId = await before.PurchaseOrderItems
                .Where(candidate => candidate.PurchaseOrderId == orderId)
                .Select(candidate => candidate.Id)
                .SingleAsync();
        }

        await inventory.ReceiveAsync(
            orderId,
            new[] { new ReceivePurchaseOrderItem(itemId, 1) });

        await using (var partialContext = database.CreateContext())
        {
            var partial = await partialContext.PurchaseOrders
                .SingleAsync(candidate => candidate.Id == orderId);
            Assert.Equal((int)PurchaseOrderStatus.PartiallyReceived, partial.Status);
        }

        await inventory.ReceiveAsync(
            orderId,
            new[] { new ReceivePurchaseOrderItem(itemId, 2) });

        await using var verify = database.CreateContext();
        var received = await verify.PurchaseOrders.SingleAsync(candidate => candidate.Id == orderId);
        Assert.Equal((int)PurchaseOrderStatus.Received, received.Status);
    }

    [Fact]
    public async Task CreateAsync_IsBlockedForRolesThatCannotRequestPurchases()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var service = CreateService(database, seed, RoleNames.ServiceAdvisor);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(new PurchaseOrderCreateRequest(
                1, 1, null, 1, 100m, null, null)));
    }

    [Fact]
    public async Task ApproveAsync_IsBlockedForInventoryStaff()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, orderId, _) = await CreateOrderAsync(database, db);
        var service = CreateService(database, seed, RoleNames.InventoryStaff);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ApproveAsync(orderId, null));
    }

    private static PurchaseOrderService CreateService(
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
            new DocumentNumberService(database.CreateFactory()),
            new StockService(
                database.CreateFactory(),
                new FakeCurrentUser
                {
                    UserId = seed.User.Id,
                    BranchId = seed.Branch.Id,
                    RoleName = roleName
                }));

    private static async Task<(SeedData Seed, int OrderId, int LineId)> CreateOrderAsync(
        SqliteTestDatabase database,
        AppDbContext db,
        int quantityOrdered = 2)
    {
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var supplier = await AddSupplierAsync(db);
        var part = await AddPartAsync(db, supplier.Id, seed.Branch.Id, quantityOnHand: 5);
        var line = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 4, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, seed, RoleNames.InventoryStaff);
        var orderId = await service.CreateAsync(new PurchaseOrderCreateRequest(
            supplier.Id, part.Id, line.Id, quantityOrdered, 150m, null, null));

        return (seed, orderId, line.Id);
    }

    private static async Task<User> AddApproverAsync(AppDbContext db, SeedData seed)
    {
        var approver = new User
        {
            BranchId = seed.Branch.Id,
            RoleId = seed.Role.Id,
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

    private static async Task<Supplier> AddSupplierAsync(AppDbContext db)
    {
        var supplier = new Supplier
        {
            Name = "Preferred Supplier",
            ContactPerson = "Supplier Contact",
            ContactNumber = "555-0400",
            Email = "supplier@example.com",
            Address = "3 Supplier Street",
            Status = SupplierStatus.Active
        };

        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        return supplier;
    }

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        int? supplierId,
        int branchId,
        int quantityOnHand)
    {
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = $"PART-{token[..8]}",
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = "Test part",
            Description = "Test part",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = 100m,
            SellingPrice = 110m,
            SupplierId = supplierId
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
}
