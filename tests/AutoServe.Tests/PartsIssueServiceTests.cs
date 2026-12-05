using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Technician;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using BranchStatus = AutoServe.Entities.Branch.BranchStatus;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class PartsIssueServiceTests
{
    [Fact]
    public async Task Queue_ContainsOnlyApprovedLinesInIssueableRepairOrdersForTheBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var part = await AddPartAsync(
            db, quantityOnHand: 5, reorderLevel: 2, branchId: seed.Branch.Id);

        var readyLine = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 2, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);
        await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 1, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Pending);
        var finishedLine = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 1, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);
        finishedLine.QuantityIssued = finishedLine.Quantity;
        await db.SaveChangesAsync();

        var closedSeed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent,
            branchCode: "CLOSED");
        var closedEstimate = await Seed.AddEstimateAsync(db, closedSeed, EstimateStatus.Sent);
        await Seed.AddPartLineAsync(
            db, closedSeed, closedEstimate.Estimate, quantity: 1, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, seed);

        var queue = await service.GetQueueAsync();

        var row = Assert.Single(queue.Items);
        Assert.Equal(readyLine.Id, row.RepairOrderPartId);
        Assert.Equal(seed.RepairOrder.RoNumber, row.RoNumber);
        Assert.Equal(2, row.QuantityNeeded);
        Assert.Equal(0, row.QuantityIssued);
        Assert.Equal(2, row.QuantityRemaining);
        Assert.Equal(5, row.BranchStock);
        Assert.Equal(PartsIssueStockLevel.InStock, row.StockLevel);
        Assert.Equal("In stock", row.StockTag);
        Assert.True(row.CanIssue);
    }

    [Fact]
    public async Task Issue_UpdatesStockAndLineInOneTransaction()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, part, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 3, stockOnHand: 10);

        await service.IssueAsync(new IssuePartRequest(line.Id, 2, technician.Id, 10));

        var storedLine = await db.RepairOrderParts.AsNoTracking().SingleAsync();
        Assert.Equal(2, storedLine.QuantityIssued);
        Assert.Equal(technician.Id, storedLine.IssuedToTechnicianId);
        Assert.Equal(seed.User.Id, storedLine.IssuedBy);
        Assert.NotNull(storedLine.IssuedAt);
        Assert.NotNull(storedLine.StockMovementId);

        var stock = await db.PartStocks.AsNoTracking().SingleAsync();
        Assert.Equal(8, stock.QuantityOnHand);

        var movement = await db.StockMovements.AsNoTracking().SingleAsync();
        Assert.Equal(movement.Id, storedLine.StockMovementId);
        Assert.Equal((int)MovementType.Issue, movement.MovementType);
        Assert.Equal(-2, movement.QuantityChange);
        Assert.Equal((int)StockReferenceType.RepairOrderPart, movement.ReferenceType);
        Assert.Equal(line.Id, movement.ReferenceId);
        Assert.Equal(8, movement.QuantityAfter);

        var audit = await db.AuditLogs.AsNoTracking().SingleAsync();
        Assert.Equal("Issue", audit.Action);
        Assert.Equal(seed.User.Id, audit.UserId);
        Assert.Equal(line.Id, audit.RecordId);
    }

    [Fact]
    public async Task PartialIssue_IsAllowedAndLineStaysInQueue()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (_, _, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 5, stockOnHand: 3);

        await service.IssueAsync(new IssuePartRequest(line.Id, 3, technician.Id, 3));

        var queue = await service.GetQueueAsync();
        var row = Assert.Single(queue.Items);

        Assert.Equal(3, row.QuantityIssued);
        Assert.Equal(2, row.QuantityRemaining);
        Assert.Equal(0, row.BranchStock);
        Assert.Equal(PartsIssueStockLevel.OutOfStock, row.StockLevel);
        Assert.False(row.CanIssue);
        Assert.True(row.NeedsPurchase);
    }

    [Fact]
    public async Task Issue_LastPartLine_ReturnsAwaitingPartsOrderToInProgress()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, _, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        seed.RepairOrder.Status = (int)RepairOrderStatus.AwaitingParts;
        await db.SaveChangesAsync();

        await service.IssueAsync(new IssuePartRequest(line.Id, 2, technician.Id, 10));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.InProgress, seed.RepairOrder.Status);

        var history = await db.RepairOrderStatusHistory
            .AsNoTracking()
            .OrderByDescending(entry => entry.Id)
            .FirstAsync();
        Assert.Equal((int)RepairOrderStatus.AwaitingParts, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.InProgress, history.ToStatus);
        Assert.Contains("All approved parts issued", history.Remarks);
    }

    [Fact]
    public async Task PartialIssue_KeepsAwaitingPartsOrderWaiting()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, _, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        seed.RepairOrder.Status = (int)RepairOrderStatus.AwaitingParts;
        await db.SaveChangesAsync();

        await service.IssueAsync(new IssuePartRequest(line.Id, 1, technician.Id, 10));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.AwaitingParts, seed.RepairOrder.Status);
        Assert.Empty(await db.RepairOrderStatusHistory.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Issue_RejectsMoreThanTheApprovedQuantity()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (_, _, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 3, technician.Id, 10)));

        Assert.Contains("approved quantity", exception.Message);
        Assert.Equal(0, (await db.RepairOrderParts.AsNoTracking().SingleAsync()).QuantityIssued);
        Assert.Equal(10, (await db.PartStocks.AsNoTracking().SingleAsync()).QuantityOnHand);
    }

    [Fact]
    public async Task Issue_RejectsWhenStockChangedSinceThePageLoaded()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (_, _, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        var exception = await Assert.ThrowsAsync<StockChangedException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, technician.Id, 9)));

        Assert.Equal("Stock changed, refresh", exception.Message);
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Equal(0, (await db.RepairOrderParts.AsNoTracking().SingleAsync()).QuantityIssued);
    }

    [Fact]
    public async Task Issue_RejectsOutOfStockAndSpecialOrderLines()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, part, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 0);

        var outOfStock = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, technician.Id, 0)));
        Assert.Contains("out of stock", outOfStock.Message);

        var estimate = await db.Estimates.AsNoTracking().SingleAsync();
        var special = await Seed.AddPartLineAsync(
            db, seed, estimate, quantity: 1, isSpecialOrder: true,
            partId: null, status: (int)RepairOrderLineStatus.Approved);

        var specialOrder = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IssueAsync(new IssuePartRequest(special.Id, 1, technician.Id, 0)));
        Assert.Contains("not linked", specialOrder.Message);
    }

    [Fact]
    public async Task Issue_RejectsInactiveTechnicianFromAnotherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, _, line, _, service) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        var inactive = new Technician
        {
            BranchId = seed.Branch.Id,
            TechnicianNo = "TECH-INACTIVE",
            FirstName = "Inactive",
            LastName = "Tech",
            ContactNumber = "555",
            Specialization = "General",
            DateHired = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = TechnicianStatus.Inactive
        };

        var otherBranch = new BranchEntity
        {
            BranchCode = "NORTH",
            Name = "North Branch",
            Address = "North Street",
            ContactNumber = "555-0199",
            Status = BranchStatus.Active
        };

        db.Technicians.Add(inactive);
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var otherBranchTech = new Technician
        {
            BranchId = otherBranch.Id,
            TechnicianNo = "TECH-NORTH",
            FirstName = "North",
            LastName = "Tech",
            ContactNumber = "555",
            Specialization = "General",
            DateHired = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = TechnicianStatus.Active
        };

        db.Technicians.Add(otherBranchTech);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, inactive.Id, 10)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, otherBranchTech.Id, 10)));
    }

    [Theory]
    [InlineData(RoleNames.Administrator)]
    [InlineData("Owner")]
    public async Task Issue_IsBlockedForOwnerAndAdministrator(string roleName)
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, _, line, technician, _) = await CreateIssueableLineAsync(
            database, db, quantity: 2, stockOnHand: 10);

        var service = CreateService(database, seed, roleName);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, technician.Id, 10)));
    }

    [Fact]
    public async Task Issue_IsBlockedForAnotherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var mainSeed = await Seed.CreateCoreAsync(db);
        var currentUser = new FakeCurrentUser
        {
            UserId = mainSeed.User.Id,
            BranchId = mainSeed.Branch.Id,
            RoleName = RoleNames.InventoryStaff
        };

        var otherSeed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.Approved,
            branchCode: "NORTH");
        var estimate = await Seed.AddEstimateAsync(db, otherSeed, EstimateStatus.Approved);
        var part = await AddPartAsync(db, quantityOnHand: 10, reorderLevel: 2, branchId: otherSeed.Branch.Id);
        var line = await Seed.AddPartLineAsync(
            db, otherSeed, estimate.Estimate, quantity: 2, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);
        var technician = await AddTechnicianAsync(db, otherSeed.Branch.Id);

        var stockService = new StockService(database.CreateFactory(), currentUser);
        var service = new PartsIssueService(
            database.CreateFactory(),
            currentUser,
            stockService,
            new StatusWorkflowService(database.CreateFactory(), currentUser));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.IssueAsync(new IssuePartRequest(line.Id, 1, technician.Id, 10)));

        var queue = await service.GetQueueAsync();
        Assert.DoesNotContain(queue.Items, row => row.RepairOrderPartId == line.Id);
    }

    [Fact]
    public async Task GetIssuedHistory_ReturnsIssuedPartsForCurrentBranchOnly_AndSupportsSearch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var (seed, part, line, technician, service) = await CreateIssueableLineAsync(
            database, db, quantity: 3, stockOnHand: 10);

        await service.IssueAsync(new IssuePartRequest(line.Id, 2, technician.Id, 10));

        // Seed another branch's issued movement — must not appear in current branch history.
        var otherSeed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.Approved,
            branchCode: "SOUTH");
        var otherEstimate = await Seed.AddEstimateAsync(db, otherSeed, EstimateStatus.Approved);
        var otherPart = await AddPartAsync(db, quantityOnHand: 10, reorderLevel: 2, branchId: otherSeed.Branch.Id);
        var otherLine = await Seed.AddPartLineAsync(
            db, otherSeed, otherEstimate.Estimate, quantity: 1, isSpecialOrder: false,
            partId: otherPart.Id, status: (int)RepairOrderLineStatus.Approved);
        var otherTech = await AddTechnicianAsync(db, otherSeed.Branch.Id);
        var otherService = CreateService(database, otherSeed);
        await otherService.IssueAsync(new IssuePartRequest(otherLine.Id, 1, otherTech.Id, 10));

        var history = await service.GetIssuedHistoryAsync(new PartsIssuedHistoryFilter());
        Assert.Equal(1, history.TotalCount);
        var row = Assert.Single(history.Items);
        Assert.Equal(seed.RepairOrder.RoNumber, row.RoNumber);
        Assert.Equal(part.PartNo, row.PartNo);
        Assert.Equal(2, row.QuantityIssued);
        Assert.Equal(8, row.QuantityAfter);
        Assert.Contains(technician.FirstName, row.TechnicianName);

        var noMatch = await service.GetIssuedHistoryAsync(new PartsIssuedHistoryFilter("DOES-NOT-EXIST"));
        Assert.Equal(0, noMatch.TotalCount);
        Assert.Empty(noMatch.Items);
    }

    private static PartsIssueService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string roleName = RoleNames.InventoryStaff)
    {
        var currentUser = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = roleName
        };

        return new PartsIssueService(
            database.CreateFactory(),
            currentUser,
            new StockService(database.CreateFactory(), currentUser),
            new StatusWorkflowService(database.CreateFactory(), currentUser));
    }

    private static async Task<(SeedData Seed, PartEntity Part, RepairOrderPart Line, Technician Technician, PartsIssueService Service)>
        CreateIssueableLineAsync(
            SqliteTestDatabase database,
            AppDbContext db,
            int quantity,
            int stockOnHand)
    {
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var part = await AddPartAsync(db, stockOnHand, reorderLevel: 2, branchId: seed.Branch.Id);
        var line = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: quantity, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);
        var technician = await AddTechnicianAsync(db, seed.Branch.Id);

        seed.RepairOrder.TechnicianId = technician.Id;
        await db.SaveChangesAsync();

        return (seed, part, line, technician, CreateService(database, seed));
    }

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        int quantityOnHand,
        int reorderLevel,
        int? branchId = null)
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
            SellingPrice = 110m
        };

        db.Parts.Add(part);
        await db.SaveChangesAsync();

        if (branchId is int id)
        {
            db.PartStocks.Add(new PartStock
            {
                PartId = part.Id,
                BranchId = id,
                QuantityOnHand = quantityOnHand,
                ReorderLevel = reorderLevel
            });
            await db.SaveChangesAsync();
        }

        return part;
    }

    private static async Task<Technician> AddTechnicianAsync(AppDbContext db, int branchId)
    {
        var token = Guid.NewGuid().ToString("N");
        var technician = new Technician
        {
            BranchId = branchId,
            TechnicianNo = $"TECH-{token[..8]}",
            FirstName = "Rico",
            LastName = "Salvador",
            ContactNumber = "555-0100",
            Specialization = "General",
            DateHired = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = TechnicianStatus.Active
        };

        db.Technicians.Add(technician);
        await db.SaveChangesAsync();

        return technician;
    }
}
