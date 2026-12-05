using AutoServe.Data;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class StockServiceTests
{
    [Fact]
    public async Task StockInAndIssue_UpdateStockAndRecordQuantityAfter()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var stockIn = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.StockIn,
            5));

        Assert.NotNull(stockIn.Movement);
        Assert.False(stockIn.RequiresApproval);
        Assert.Equal(5, stockIn.Movement!.QuantityChange);
        Assert.Equal(15, stockIn.Movement.QuantityAfter);
        Assert.Equal(part.CostPrice, stockIn.Movement.UnitCost);
        Assert.Equal(seed.User.Id, stockIn.Movement.PerformedBy);
        Assert.Null(stockIn.Movement.ApprovedBy);

        var issue = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Issue,
            3,
            StockReferenceType.RepairOrderPart,
            42));

        Assert.Equal(-3, issue.Movement!.QuantityChange);
        Assert.Equal(12, issue.Movement.QuantityAfter);
        Assert.Equal((int)StockReferenceType.RepairOrderPart, issue.Movement.ReferenceType);
        Assert.Equal(42, issue.Movement.ReferenceId);

        var stock = await db.PartStocks.AsNoTracking().SingleAsync();
        Assert.Equal(12, stock.QuantityOnHand);
    }

    [Fact]
    public async Task PostingBelowZero_IsRejectedAndRolledBack()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(new StockMovementRequest(
                seed.Branch.Id,
                part.Id,
                MovementType.Issue,
                11)));

        Assert.Contains("cannot go below zero", exception.Message);
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Equal(10, (await db.PartStocks.AsNoTracking().SingleAsync()).QuantityOnHand);
    }

    [Fact]
    public async Task DamageAndAdjustment_RequireAReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var damage = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(new StockMovementRequest(
                seed.Branch.Id,
                part.Id,
                MovementType.Damage,
                1)));

        Assert.Contains("reason is required", damage.Message);

        var adjustment = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(new StockMovementRequest(
                seed.Branch.Id,
                part.Id,
                MovementType.Adjustment,
                -1)));

        Assert.Contains("reason is required", adjustment.Message);
        Assert.Empty(await db.StockMovements.ToListAsync());
    }

    [Fact]
    public async Task OverThreshold_CreatesPendingApprovalAndPostsNothing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Damage,
            60));

        Assert.True(result.RequiresApproval);
        Assert.Null(result.Movement);
        Assert.NotNull(result.ApprovalRequestId);
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Equal(10, (await db.PartStocks.AsNoTracking().SingleAsync()).QuantityOnHand);

        var approval = await db.ApprovalRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ApprovalRequestTypes.StockAdjustment, approval.RequestType);
        Assert.Equal(ApprovalRequestStatus.Pending, approval.Status);
        Assert.Equal(6000m, approval.Amount);
        Assert.Equal(part.Id, approval.PartId);
        Assert.Equal((int)MovementType.Damage, approval.MovementType);
        Assert.Equal(-60, approval.QuantityChange);
        Assert.Equal(seed.User.Id, approval.RequestedBy);
    }

    [Fact]
    public async Task AtThreshold_PostsImmediately()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db, quantityOnHand: 100);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Damage,
            50,
            Reason: "Damaged in transit"));

        Assert.False(result.RequiresApproval);
        Assert.NotNull(result.Movement);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task Approval_PostsWithApprovedBy_AndNonManagerRequesterCannotApproveOwnRequest()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db, quantityOnHand: 100);

        var pending = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Damage,
            60));

        var approvalRequestId = pending.ApprovalRequestId
            ?? throw new InvalidOperationException("Expected a pending approval request.");

        var selfApproval = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ApproveAsync(approvalRequestId));
        Assert.Contains("Only a Branch Manager", selfApproval.Message);

        var approver = await AddApproverAsync(db, seed);
        var approverService = new StockService(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = approver.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.BranchManager
            });

        var movement = await approverService.ApproveAsync(approvalRequestId, "Checked");

        Assert.Equal(-60, movement.QuantityChange);
        Assert.Equal(40, movement.QuantityAfter);
        Assert.Equal(seed.User.Id, movement.PerformedBy);
        Assert.Equal(approver.Id, movement.ApprovedBy);

        Assert.Equal(40, (await db.PartStocks.AsNoTracking().SingleAsync()).QuantityOnHand);

        var approval = await db.ApprovalRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ApprovalRequestStatus.Approved, approval.Status);
        Assert.Equal(approver.Id, approval.DecidedBy);
        Assert.Equal("Checked", approval.DecisionRemarks);
        Assert.False(approval.IsSelfApproved);
    }

    [Fact]
    public async Task Approval_BranchManagerMaySelfApproveOwnRequest()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, _) = await CreateAsync(database, db, quantityOnHand: 100);

        var managerService = new StockService(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.BranchManager
            });

        var pending = await managerService.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Damage,
            60));

        var approvalRequestId = pending.ApprovalRequestId
            ?? throw new InvalidOperationException("Expected a pending approval request.");

        var movement = await managerService.ApproveAsync(approvalRequestId);

        Assert.Equal(-60, movement.QuantityChange);
        Assert.Equal(seed.User.Id, movement.ApprovedBy);

        var approval = await db.ApprovalRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ApprovalRequestStatus.Approved, approval.Status);
        Assert.True(approval.IsSelfApproved);
    }

    [Fact]
    public async Task IssueOverThreshold_PostsImmediatelyWithoutApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db, quantityOnHand: 1000);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Issue,
            60,
            StockReferenceType.RepairOrderPart,
            42));

        Assert.False(result.RequiresApproval);
        Assert.NotNull(result.Movement);
        Assert.Equal(-60, result.Movement!.QuantityChange);
        Assert.Equal(940, result.Movement.QuantityAfter);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task StockInOverThreshold_PostsImmediatelyWithoutApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.StockIn,
            60));

        Assert.False(result.RequiresApproval);
        Assert.NotNull(result.Movement);
        Assert.Equal(60, result.Movement!.QuantityChange);
        Assert.Equal(70, result.Movement.QuantityAfter);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task ReturnOverThreshold_PostsImmediatelyWithoutApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Return,
            60,
            StockReferenceType.RepairOrderPart,
            42));

        Assert.False(result.RequiresApproval);
        Assert.NotNull(result.Movement);
        Assert.Equal(60, result.Movement!.QuantityChange);
        Assert.Equal(70, result.Movement.QuantityAfter);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task AdjustmentOverThreshold_CreatesPendingApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var result = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.Adjustment,
            -60,
            Reason: "Inventory correction"));

        Assert.True(result.RequiresApproval);
        Assert.Null(result.Movement);
        Assert.NotNull(result.ApprovalRequestId);
        Assert.Empty(await db.StockMovements.ToListAsync());

        var approval = await db.ApprovalRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ApprovalRequestTypes.StockAdjustment, approval.RequestType);
        Assert.Equal(ApprovalRequestStatus.Pending, approval.Status);
        Assert.Equal(6000m, approval.Amount);
        Assert.Equal((int)MovementType.Adjustment, approval.MovementType);
        Assert.Equal(-60, approval.QuantityChange);
    }

    [Fact]
    public async Task Reverse_PostsOppositeMovementWithoutChangingTheOriginal()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var original = await service.PostAsync(new StockMovementRequest(
            seed.Branch.Id,
            part.Id,
            MovementType.StockIn,
            5));
        var originalId = original.Movement!.Id;

        var reversal = await service.ReverseAsync(originalId, "Miscounted during delivery");

        Assert.NotNull(reversal.Movement);
        Assert.NotEqual(originalId, reversal.Movement!.Id);
        Assert.Equal(MovementType.Adjustment, (MovementType)reversal.Movement.MovementType);
        Assert.Equal(-5, reversal.Movement.QuantityChange);
        Assert.Equal(10, reversal.Movement.QuantityAfter);
        Assert.Equal("Miscounted during delivery", reversal.Movement.Reason);

        var storedOriginal = await db.StockMovements
            .AsNoTracking()
            .SingleAsync(movement => movement.Id == originalId);
        Assert.Equal(5, storedOriginal.QuantityChange);
        Assert.Equal(10, (await db.PartStocks.AsNoTracking().SingleAsync()).QuantityOnHand);
        Assert.Equal(2, await db.StockMovements.CountAsync());
    }

    [Fact]
    public async Task ReferenceIsRequiredForSourceMovements()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var (seed, part, service) = await CreateAsync(database, db);

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(new StockMovementRequest(
                seed.Branch.Id,
                part.Id,
                MovementType.Issue,
                1,
                StockReferenceType.PurchaseOrderItem)));

        Assert.Contains("must reference its source record", missing.Message);
    }

    private static async Task<(SeedData Seed, PartEntity Part, StockService Service)> CreateAsync(
        SqliteTestDatabase database,
        AppDbContext db,
        int quantityOnHand = 10,
        decimal costPrice = 100m)
    {
        var seed = await Seed.CreateCoreAsync(db);
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = $"PART-{token[..8]}",
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = "Test part",
            Description = "Test part",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = costPrice,
            SellingPrice = costPrice + 10m
        };

        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.Add(new PartStock
        {
            PartId = part.Id,
            BranchId = seed.Branch.Id,
            QuantityOnHand = quantityOnHand,
            ReorderLevel = 2
        });
        await db.SaveChangesAsync();

        var service = new StockService(
            database.CreateFactory(),
            new FakeCurrentUser
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.InventoryStaff
            });

        return (seed, part, service);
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
}
