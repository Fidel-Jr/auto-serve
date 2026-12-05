using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Part;
using AutoServe.Services.Approvals;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;
using PurchaseOrderEntity = AutoServe.Entities.Part.PurchaseOrder;

namespace AutoServe.Tests;

public sealed class ApprovalsInboxTests
{
    [Fact]
    public async Task PendingInbox_ListsOnlyUndecidedPurchaseOrdersAndStockAdjustments()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, order, admin, _, _) = await SeedInboxAsync(db);

        var service = CreateService(database, AsManager(seed, admin));
        var page = await service.GetPendingAsync(new ApprovalInboxFilter(null, null, null, 1, 10));

        Assert.Equal(3, page.TotalCount);

        var purchaseOrder = Assert.Single(page.Items, row => row.IsPurchaseOrder);
        Assert.Equal("PO-MAIN-0001", purchaseOrder.ReferenceLabel);
        Assert.Equal("Preferred Supplier", purchaseOrder.Detail.Split('·')[0].Trim());
        Assert.Equal(300m, purchaseOrder.Amount);
        Assert.True(purchaseOrder.CanDecide);

        var stockAdjustment = Assert.Single(page.Items, row => row.IsStockAdjustment);
        Assert.Equal("PAD-001", stockAdjustment.ReferenceLabel);
        Assert.Contains("Adjustment -2", stockAdjustment.Detail);
        Assert.Equal(400m, stockAdjustment.Amount);
        Assert.True(stockAdjustment.CanDecide);

        var estimateDiscount = Assert.Single(page.Items, row => row.IsEstimateDiscount);
        Assert.Equal("Estimate discount", estimateDiscount.RequestTypeText);
        Assert.Equal(300m, estimateDiscount.Amount);

        var stats = await service.GetStatsAsync(null);
        Assert.Equal(2, stats.Total);
        Assert.Equal(1, stats.PurchaseOrders);
        Assert.Equal(1, stats.StockAdjustments);

        var purchaseOrders = await service.GetPendingAsync(new ApprovalInboxFilter(
            null,
            ApprovalRequestTypes.PurchaseOrder,
            null,
            1,
            10));
        Assert.Single(purchaseOrders.Items);
        Assert.True(purchaseOrders.Items[0].IsPurchaseOrder);

        var search = await service.GetPendingAsync(new ApprovalInboxFilter(
            null,
            null,
            "pad-001",
            1,
            10));
        Assert.Single(search.Items);
        Assert.True(search.Items[0].IsStockAdjustment);

        var branchFiltered = await service.GetPendingAsync(new ApprovalInboxFilter(
            seed.Branch.Id,
            null,
            null,
            1,
            10));
        Assert.Equal(3, branchFiltered.TotalCount);

        var context = await service.GetContextAsync();
        Assert.False(context.CanSelectBranch);
        Assert.Equal(seed.Branch.Id, Assert.Single(context.Branches).Id);

        Assert.Equal((int)PurchaseOrderStatus.PendingApproval, order.Status);
    }

    [Fact]
    public async Task ApproveAsync_PostsStockAdjustmentRequestedBySomeoneElse()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, _, admin, requester, part) = await SeedInboxAsync(db);


        var stockUser = new FakeCurrentUser
        {
            UserId = requester.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.InventoryStaff
        };
        var stockService = new StockService(database.CreateFactory(), stockUser);

        var posted = await stockService.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Adjustment,
            60,
            Reason: "Overflow recount"));

        Assert.True(posted.RequiresApproval);

        var approval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.StockAdjustment &&
            request.Status == ApprovalRequestStatus.Pending &&
            request.Reason == "Overflow recount");

        var service = CreateService(database, AsManager(seed, admin));
        await service.ApproveAsync(approval.Id, "Checked against the count sheet");

        await using var verify = database.CreateContext();

        var movement = await verify.StockMovements.SingleAsync();
        Assert.Equal(60, movement.QuantityChange);
        Assert.Equal(70, movement.QuantityAfter);
        Assert.Equal(requester.Id, movement.PerformedBy);
        Assert.Equal(admin.Id, movement.ApprovedBy);

        var stored = await verify.ApprovalRequests.SingleAsync(request => request.Id == approval.Id);
        Assert.Equal(ApprovalRequestStatus.Approved, stored.Status);
        Assert.Equal(admin.Id, stored.DecidedBy);
        Assert.Equal("Checked against the count sheet", stored.DecisionRemarks);

        var stats = await CreateService(database, AsManager(seed, admin)).GetStatsAsync(null);
        Assert.Equal(2, stats.Total);
        Assert.Equal(1, stats.PurchaseOrders);
        Assert.Equal(1, stats.StockAdjustments);
    }

    [Fact]
    public async Task ApproveAndRejectAsync_DecidePurchaseOrders()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, firstOrder, admin, _, _) = await SeedInboxAsync(db);

        var service = CreateService(database, AsManager(seed, admin));
        var firstApproval = await db.ApprovalRequests.SingleAsync(request =>
            request.RequestType == ApprovalRequestTypes.PurchaseOrder);

        await service.ApproveAsync(firstApproval.Id, "Approved");

        await using (var check = database.CreateContext())
        {
            var approved = await check.PurchaseOrders.SingleAsync(order => order.Id == firstOrder.Id);
            Assert.Equal((int)PurchaseOrderStatus.Approved, approved.Status);
            Assert.Equal(admin.Id, approved.ApprovedBy);

            var approval = await check.ApprovalRequests.SingleAsync(request => request.Id == firstApproval.Id);
            Assert.Equal(ApprovalRequestStatus.Approved, approval.Status);
            Assert.Equal(admin.Id, approval.DecidedBy);
        }

        var (secondOrder, secondApprovalId) = await AddPendingPurchaseOrderAsync(
            db,
            firstOrder.BranchId,
            firstOrder.SupplierId,
            firstOrder.CreatedBy,
            "PO-MAIN-0002");

        var missingReason = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RejectAsync(secondApprovalId, "   "));
        Assert.Contains("reason for rejecting", missingReason.Message);

        await service.RejectAsync(secondApprovalId, "Over budget");

        await using var verify = database.CreateContext();

        var rejected = await verify.PurchaseOrders.SingleAsync(order => order.Id == secondOrder);
        Assert.Equal((int)PurchaseOrderStatus.Rejected, rejected.Status);

        var rejectedApproval = await verify.ApprovalRequests.SingleAsync(
            request => request.Id == secondApprovalId);
        Assert.Equal(ApprovalRequestStatus.Rejected, rejectedApproval.Status);
        Assert.Equal("Over budget", rejectedApproval.DecisionRemarks);
    }

    [Fact]
    public async Task BranchManagerMayDecideOwnRequest_AndItIsMarkedSelfApproved()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, _, admin, _, _) = await SeedInboxAsync(db);

        db.ApprovalRequests.Add(new ApprovalRequest
        {
            BranchId = seed.Branch.Id,
            RequestType = ApprovalRequestTypes.EstimateDiscount,
            ReferenceType = ApprovalReferenceTypes.Estimate,
            ReferenceId = 2,
            Amount = 600m,
            Reason = "Own request",
            RequestedBy = admin.Id,
            Status = ApprovalRequestStatus.Pending
        });
        await db.SaveChangesAsync();

        var own = await db.ApprovalRequests.SingleAsync(request => request.Reason == "Own request");

        var service = CreateService(database, AsManager(seed, admin));

        var page = await service.GetPendingAsync(new ApprovalInboxFilter(null, null, "Own request", 1, 10));
        var row = Assert.Single(page.Items);
        Assert.True(row.CanDecide);
        Assert.True(row.IsOwnRequest);

        await service.ApproveAsync(own.Id, null);

        await using var verify = database.CreateContext();
        var stored = await verify.ApprovalRequests.SingleAsync(request => request.Id == own.Id);
        Assert.Equal(ApprovalRequestStatus.Approved, stored.Status);
        Assert.True(stored.IsSelfApproved);
        Assert.Equal(admin.Id, stored.DecidedBy);
    }

    [Fact]
    public async Task AdministratorIsBlockedFromApprovals()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, _, _, _, _) = await SeedInboxAsync(db);

        var administrator = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Administrator
        });

        var error = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => administrator.GetPendingAsync(new ApprovalInboxFilter(null, null, null, 1, 10)));

        Assert.Contains("Only a Branch Manager", error.Message);
    }

    private static FakeCurrentUser AsManager(SeedData seed, User admin) =>
        new()
        {
            UserId = admin.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.BranchManager
        };

    private static ApprovalsService CreateService(
        SqliteTestDatabase database,
        FakeCurrentUser currentUser) =>
        new(
            database.CreateFactory(),
            currentUser,
            new StockService(database.CreateFactory(), currentUser),
            new PurchaseOrderService(
                database.CreateFactory(),
                currentUser,
                new DocumentNumberService(database.CreateFactory()),
                new StockService(database.CreateFactory(), currentUser)),
            new FakeRefundVoidService());

    private static async Task<(SeedData Seed, PurchaseOrderEntity Order, User Admin, User Requester, PartEntity Part)> SeedInboxAsync(
        AppDbContext db)
    {
        var seed = await Seed.CreateCoreAsync(db);
        var requester = await AddUserAsync(db, seed, "Test Requester", RoleNames.InventoryStaff);
        var admin = await AddUserAsync(db, seed, "Test Manager", RoleNames.BranchManager);
        var part = await AddPartAsync(db, seed.Branch.Id, "PAD-001", "Brake pad set", 200m);
        var supplier = await AddSupplierAsync(db);

        var order = await AddPendingPurchaseOrderAsync(
            db,
            seed.Branch.Id,
            supplier.Id,
            requester.Id,
            "PO-MAIN-0001");

        var purchaseOrder = await db.PurchaseOrders.SingleAsync(candidate => candidate.Id == order.OrderId);

        db.ApprovalRequests.AddRange(
            new ApprovalRequest
            {
                BranchId = seed.Branch.Id,
                RequestType = ApprovalRequestTypes.StockAdjustment,
                ReferenceType = (int)StockReferenceType.None,
                ReferenceId = 0,
                PartId = part.Id,
                MovementType = (int)MovementType.Adjustment,
                QuantityChange = -2,
                Amount = 400m,
                Reason = "Cycle count correction",
                RequestedBy = requester.Id,
                Status = ApprovalRequestStatus.Pending
            },
            new ApprovalRequest
            {
                BranchId = seed.Branch.Id,
                RequestType = ApprovalRequestTypes.StockAdjustment,
                ReferenceType = (int)StockReferenceType.None,
                ReferenceId = 0,
                PartId = part.Id,
                MovementType = (int)MovementType.Adjustment,
                QuantityChange = -1,
                Amount = 600m,
                Reason = "Already decided",
                RequestedBy = requester.Id,
                Status = ApprovalRequestStatus.Approved
            },
            new ApprovalRequest
            {
                BranchId = seed.Branch.Id,
                RequestType = ApprovalRequestTypes.EstimateDiscount,
                ReferenceType = ApprovalReferenceTypes.Estimate,
                ReferenceId = 1,
                Amount = 300m,
                Reason = "Large discount",
                RequestedBy = requester.Id,
                Status = ApprovalRequestStatus.Pending
            });

        await db.SaveChangesAsync();

        return (seed, purchaseOrder, admin, requester, part);
    }

    private static async Task<(int OrderId, int ApprovalRequestId)> AddPendingPurchaseOrderAsync(
        AppDbContext db,
        int branchId,
        int supplierId,
        int createdBy,
        string poNumber)
    {
        var now = DateTime.UtcNow;

        var order = new PurchaseOrderEntity
        {
            BranchId = branchId,
            PoNumber = poNumber,
            SupplierId = supplierId,
            Status = (int)PurchaseOrderStatus.PendingApproval,
            CreatedBy = createdBy,
            TotalCost = 300m,
            CreatedAt = now,
            UpdatedAt = now
        };

        order.Items.Add(new PurchaseOrderItem
        {
            Description = "Brake pad set",
            QuantityOrdered = 2,
            QuantityReceived = 0,
            UnitCost = 150m,
            LineTotal = 300m,
            CreatedAt = now,
            UpdatedAt = now
        });

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync();

        var approval = new ApprovalRequest
        {
            BranchId = branchId,
            RequestType = ApprovalRequestTypes.PurchaseOrder,
            ReferenceType = ApprovalReferenceTypes.PurchaseOrder,
            ReferenceId = order.Id,
            Amount = 300m,
            Reason = $"Purchase request {poNumber}",
            RequestedBy = createdBy,
            Status = ApprovalRequestStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.ApprovalRequests.Add(approval);
        await db.SaveChangesAsync();

        return (order.Id, approval.Id);
    }

    private static async Task<User> AddUserAsync(
        AppDbContext db,
        SeedData seed,
        string fullName,
        string roleName)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Name == roleName);

        if (role is null)
        {
            role = new Role { Name = roleName, Description = roleName, IsSystem = true };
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

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        int branchId,
        string partNo,
        string name,
        decimal costPrice)
    {
        var token = Guid.NewGuid().ToString("N");

        var part = new PartEntity
        {
            PartNo = partNo,
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = name,
            Description = name,
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = costPrice,
            SellingPrice = costPrice + 10m
        };

        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.Add(new PartStock
        {
            BranchId = branchId,
            PartId = part.Id,
            QuantityOnHand = 10,
            ReorderLevel = 2
        });

        await db.SaveChangesAsync();
        return part;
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
}
