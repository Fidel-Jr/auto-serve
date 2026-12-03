using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class StockMovementsServiceTests
{
    [Fact]
    public async Task Movements_AreScopedToOwnBranchAndFilteredServerSide()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var otherBranch = await AddBranchAsync(db, "OTHER");
        var part = await AddPartAsync(db, "BRAKE-001", "Brake pads", 100m);
        var otherPart = await AddPartAsync(db, "OIL-001", "Oil filter", 50m);

        await AddMovementAsync(db, seed.Branch.Id, seed.User.Id, part.Id, MovementType.StockIn, 5, 15, new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc));
        await AddMovementAsync(db, seed.Branch.Id, seed.User.Id, part.Id, MovementType.Damage, -2, 13, new DateTime(2026, 11, 3, 8, 0, 0, DateTimeKind.Utc), "Cracked");
        await AddMovementAsync(db, seed.Branch.Id, seed.User.Id, otherPart.Id, MovementType.StockIn, 4, 4, new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc));
        await AddMovementAsync(db, otherBranch.Id, seed.User.Id, part.Id, MovementType.StockIn, 9, 9, new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc));

        var currentUser = new FakeCurrentUser(AutoServe.Services.Auth.Permissions.BranchesViewAll)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.InventoryStaff
        };
        var service = CreateService(database, currentUser);

        var all = await service.GetMovementsAsync(new StockMovementFilter(
            null, null, null, null, null, 1, 10));

        Assert.Equal(3, all.TotalCount);
        Assert.DoesNotContain(all.Items, row => row.BranchName == otherBranch.Name);
        Assert.Equal("Brake pads", all.Items[0].PartName);
        Assert.True(all.Items[0].CreatedAt > all.Items[1].CreatedAt);

        var forcedOtherBranch = await service.GetMovementsAsync(new StockMovementFilter(
            otherBranch.Id, null, null, null, null, 1, 10));
        Assert.Equal(3, forcedOtherBranch.TotalCount);

        var damage = await service.GetMovementsAsync(new StockMovementFilter(
            null, (int)MovementType.Damage, null, null, null, 1, 10));

        Assert.Single(damage.Items);
        Assert.Equal(-2, damage.Items[0].QuantityChange);
        Assert.Equal("Cracked", damage.Items[0].Reason);

        var search = await service.GetMovementsAsync(new StockMovementFilter(
            null, null, "oil", null, null, 1, 10));

        Assert.Single(search.Items);
        Assert.Equal("OIL-001", search.Items[0].PartNo);

        var dateRange = await service.GetMovementsAsync(new StockMovementFilter(
            null, null, null, new DateTime(2026, 11, 2), new DateTime(2026, 11, 2), 1, 10));

        Assert.Single(dateRange.Items);
        Assert.Equal("OIL-001", dateRange.Items[0].PartNo);

        var paged = await service.GetMovementsAsync(new StockMovementFilter(
            null, null, null, null, null, 2, 2));

        Assert.Equal(3, paged.TotalCount);
        Assert.Single(paged.Items);
    }

    [Fact]
    public async Task Administrator_CanSeeAndFilterEveryBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var otherBranch = await AddBranchAsync(db, "NORTH");
        var part = await AddPartAsync(db, "FILTER-1", "Air filter", 80m);

        await AddMovementAsync(db, seed.Branch.Id, seed.User.Id, part.Id, MovementType.StockIn, 1, 1, DateTime.UtcNow.AddMinutes(-5));
        await AddMovementAsync(db, otherBranch.Id, seed.User.Id, part.Id, MovementType.StockIn, 2, 2, DateTime.UtcNow);

        var administrator = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Administrator
        };
        var service = CreateService(database, administrator);

        var all = await service.GetMovementsAsync(new StockMovementFilter(
            null, null, null, null, null, 1, 10));
        Assert.Equal(2, all.TotalCount);

        var north = await service.GetMovementsAsync(new StockMovementFilter(
            otherBranch.Id, null, null, null, null, 1, 10));
        Assert.Single(north.Items);
        Assert.Equal(otherBranch.Name, north.Items[0].BranchName);

        var context = await service.GetContextAsync();
        Assert.True(context.CanSelectBranch);
        Assert.False(context.CanPost);
        Assert.Equal(2, context.Branches.Count);
    }

    [Fact]
    public async Task PendingAdjustments_ListOnlyUndecidedStockAdjustments()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, "PAD-001", "Brake pad set", 200m);

        db.ApprovalRequests.AddRange(
            NewApproval(seed, part.Id, ApprovalRequestTypes.StockAdjustment, ApprovalRequestStatus.Pending, 400m, "Pending adjustment"),
            NewApproval(seed, part.Id, ApprovalRequestTypes.StockAdjustment, ApprovalRequestStatus.Approved, 600m, "Already approved"),
            NewApproval(seed, part.Id, ApprovalRequestTypes.EstimateDiscount, ApprovalRequestStatus.Pending, 300m, "Estimate discount"));
        await db.SaveChangesAsync();

        var service = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.BranchManager
        });

        var pending = await service.GetPendingAdjustmentsAsync(new PendingStockAdjustmentFilter(
            null, null, 1, 10));

        var row = Assert.Single(pending.Items);
        Assert.Equal("Pending adjustment", row.Reason);
        Assert.Equal(400m, row.Amount);
        Assert.Equal("Brake pad set", row.PartName);
    }

    [Fact]
    public async Task Return_IsLimitedToIssuedQuantityMinusPreviousReturns()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, "RET-001", "Returnable part", 100m);
        await AddStockAsync(db, seed.Branch.Id, part.Id, 10);
        var line = await AddIssuedLineAsync(db, seed, part.Id, issued: 5);

        var service = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.InventoryStaff
        });

        var tooMany = await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(
            new PostStockMovementRequest(MovementType.Return, part.Id, 6, RepairOrderPartId: line.Id)));

        Assert.Contains("cannot return more", tooMany.Message);

        var posted = await service.PostAsync(new PostStockMovementRequest(
            MovementType.Return,
            part.Id,
            3,
            Reason: "Unused by technician",
            RepairOrderPartId: line.Id));

        Assert.NotNull(posted.Movement);
        Assert.Equal(3, posted.Movement!.QuantityChange);
        Assert.Equal((int)StockReferenceType.RepairOrderPart, posted.Movement.ReferenceType);
        Assert.Equal(line.Id, posted.Movement.ReferenceId);

        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(
            new PostStockMovementRequest(MovementType.Return, part.Id, 3, RepairOrderPartId: line.Id)));

        Assert.Contains("cannot return more", second.Message);

        var form = await service.GetFormContextAsync();
        var returnLine = Assert.Single(form.ReturnLines);
        Assert.Equal(2, returnLine.QuantityRemaining);
        Assert.Equal(3, returnLine.QuantityReturned);
    }

    [Fact]
    public async Task StockIn_RequiresReasonAndStoresTheEnteredUnitCost()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, "COST-001", "Costed part", 100m);
        await AddStockAsync(db, seed.Branch.Id, part.Id, 10);

        var service = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.InventoryStaff
        });

        var missingReason = await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(
            new PostStockMovementRequest(MovementType.StockIn, part.Id, 2)));

        Assert.Contains("reason for the stock-in", missingReason.Message);

        var posted = await service.PostAsync(new PostStockMovementRequest(
            MovementType.StockIn,
            part.Id,
            2,
            UnitCost: 250m,
            Reason: "Supplier delivery"));

        Assert.NotNull(posted.Movement);
        Assert.Equal(250m, posted.Movement!.UnitCost);
        Assert.Equal(12, posted.Movement.QuantityAfter);
    }

    [Fact]
    public async Task AdministratorAndServiceAdvisorCannotRecordMovements()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(db, "DENY-001", "Restricted part", 10m);
        await AddStockAsync(db, seed.Branch.Id, part.Id, 5);

        var administrator = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Administrator
        });
        var advisor = CreateService(database, new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.ServiceAdvisor
        });

        var adminError = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => administrator.PostAsync(
            new PostStockMovementRequest(MovementType.StockIn, part.Id, 1, Reason: "Not allowed")));
        var advisorError = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => advisor.PostAsync(
            new PostStockMovementRequest(MovementType.StockIn, part.Id, 1, Reason: "Not allowed")));

        Assert.Contains("Only Inventory Staff or a Branch Manager", adminError.Message);
        Assert.Contains("Only Inventory Staff or a Branch Manager", advisorError.Message);
    }

    private static StockMovementsService CreateService(
        SqliteTestDatabase database,
        FakeCurrentUser currentUser) =>
        new(
            database.CreateFactory(),
            currentUser,
            new StockService(database.CreateFactory(), currentUser));

    private static async Task<Branch> AddBranchAsync(AppDbContext db, string code)
    {
        var branch = new Branch
        {
            BranchCode = code,
            Name = $"Branch {code}",
            Address = "1 Test Street",
            ContactNumber = "555-0100",
            Status = BranchStatus.Active
        };

        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        return branch;
    }

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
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
        return part;
    }

    private static async Task AddStockAsync(AppDbContext db, int branchId, int partId, int quantity)
    {
        db.PartStocks.Add(new PartStock
        {
            BranchId = branchId,
            PartId = partId,
            QuantityOnHand = quantity,
            ReorderLevel = 1
        });

        await db.SaveChangesAsync();
    }

    private static async Task<StockMovement> AddMovementAsync(
        AppDbContext db,
        int branchId,
        int userId,
        int partId,
        MovementType type,
        int quantityChange,
        int quantityAfter,
        DateTime createdAt,
        string? reason = null)
    {
        var movement = new StockMovement
        {
            BranchId = branchId,
            PartId = partId,
            MovementType = (int)type,
            QuantityChange = quantityChange,
            QuantityAfter = quantityAfter,
            UnitCost = 100m,
            ReferenceType = (int)StockReferenceType.None,
            Reason = reason,
            PerformedBy = userId,
            CreatedAt = createdAt
        };

        db.StockMovements.Add(movement);
        await db.SaveChangesAsync();
        return movement;
    }

    private static ApprovalRequest NewApproval(
        SeedData seed,
        int partId,
        int requestType,
        int status,
        decimal amount,
        string reason) =>
        new()
        {
            BranchId = seed.Branch.Id,
            RequestType = requestType,
            ReferenceType = (int)StockReferenceType.None,
            ReferenceId = 0,
            PartId = partId,
            MovementType = (int)MovementType.Adjustment,
            QuantityChange = -2,
            Amount = amount,
            Reason = reason,
            RequestedBy = seed.User.Id,
            Status = status
        };

    private static async Task<RepairOrderPart> AddIssuedLineAsync(
        AppDbContext db,
        SeedData seed,
        int partId,
        int issued)
    {
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var line = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: issued,
            partId: partId,
            isSpecialOrder: false,
            status: (int)RepairOrderLineStatus.Approved);

        line.QuantityIssued = issued;
        line.IssuedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return line;
    }
}

