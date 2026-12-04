using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Technician;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class RepairOrderServiceTests
{
    [Fact]
    public async Task UpdateAsync_PersistsChangesAndWritesAuditLog()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.PendingInspection);
        var technician = await AddTechnicianAsync(db, seed.Branch.Id);
        var service = CreateService(database, seed);

        await service.UpdateAsync(new UpdateRepairOrderRequest(
            seed.RepairOrder.Id,
            "Updated complaint",
            " Updated service ",
            13000,
            technician.Id));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal("Updated complaint", seed.RepairOrder.Complaint);
        Assert.Equal("Updated service", seed.RepairOrder.RequestedService);
        Assert.Equal(13000, seed.RepairOrder.MileageIn);
        Assert.Equal(technician.Id, seed.RepairOrder.TechnicianId);

        var audit = Assert.Single(await db.AuditLogs.ToListAsync());
        Assert.Equal("Updated", audit.Action);
        Assert.Equal("RepairOrders", audit.TableName);
        Assert.Contains("Updated complaint", audit.NewValues ?? string.Empty);
    }

    [Fact]
    public async Task UpdateAsync_BlocksClosedOrders()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Completed);
        var technician = await AddTechnicianAsync(db, seed.Branch.Id);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateAsync(new UpdateRepairOrderRequest(
                seed.RepairOrder.Id,
                "Updated complaint",
                "Updated service",
                13000,
                technician.Id)));

        Assert.Contains("Closed repair orders cannot be edited", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_RequiresAnActiveTechnicianFromTheBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var technician = await AddTechnicianAsync(db, seed.Branch.Id, TechnicianStatus.Inactive);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateAsync(new UpdateRepairOrderRequest(
                seed.RepairOrder.Id,
                "Updated complaint",
                "Updated service",
                13000,
                technician.Id)));

        Assert.Contains("active technician from your branch", exception.Message);
    }

    [Fact]
    public async Task CancelAsync_UsesWorkflowAndStoresReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var service = CreateService(database, seed);

        await service.CancelAsync(new CancelRepairOrderRequest(
            seed.RepairOrder.Id,
            " Customer requested cancellation. "));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.Cancelled, seed.RepairOrder.Status);
        Assert.Equal("Customer requested cancellation.", seed.RepairOrder.CancelReason);

        var history = Assert.Single(await db.RepairOrderStatusHistory.ToListAsync());
        Assert.Equal((int)RepairOrderStatus.InProgress, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.Cancelled, history.ToStatus);
        Assert.Equal("Customer requested cancellation.", history.Remarks);
        Assert.Contains(await db.AuditLogs.ToListAsync(), audit => audit.Action == "StatusChanged");
    }

    [Fact]
    public async Task CancelAsync_RequiresAReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CancelAsync(new CancelRepairOrderRequest(seed.RepairOrder.Id, "   ")));

        Assert.Contains("cancellation reason", exception.Message);
    }

    [Fact]
    public async Task CompleteAsync_RecordsActualsReturnsUnusedPartsAndCompletesOrder()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimate.Estimate,
            hours: 1.5m,
            status: (int)RepairOrderLineStatus.Approved,
            description: "Replace brake pads");
        var part = await AddCatalogPartAsync(db, seed.Branch.Id, quantityOnHand: 3);
        var partLine = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 5,
            partId: part.Id,
            status: (int)RepairOrderLineStatus.Approved,
            description: "Brake pad set");
        partLine.QuantityIssued = 5;
        await db.SaveChangesAsync();
        var service = CreateService(database, seed);

        await service.CompleteAsync(new CompleteRepairOrderRequest(
            seed.RepairOrder.Id,
            new[] { new CompleteRepairOrderLaborInput(labor.Id, 2.25m) },
            new[] { new CompleteRepairOrderPartInput(partLine.Id, 3) },
            "  Road tested and ready.  "));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        await db.Entry(labor).ReloadAsync();
        await db.Entry(partLine).ReloadAsync();

        Assert.Equal((int)RepairOrderStatus.Completed, seed.RepairOrder.Status);
        Assert.Equal("Road tested and ready.", seed.RepairOrder.CompletionNote);
        Assert.Equal(seed.User.Id, seed.RepairOrder.CompletedBy);
        Assert.NotNull(seed.RepairOrder.CompletedAt);
        Assert.Equal(2.25m, labor.ActualHours);
        Assert.Equal(3, partLine.QuantityUsed);

        var stock = await db.PartStocks.SingleAsync(item => item.PartId == part.Id);
        await db.Entry(stock).ReloadAsync();
        Assert.Equal(5, stock.QuantityOnHand);

        var movement = Assert.Single(await db.StockMovements.ToListAsync());
        Assert.Equal((int)MovementType.Return, movement.MovementType);
        Assert.Equal(2, movement.QuantityChange);
        Assert.Equal((int)StockReferenceType.RepairOrderPart, movement.ReferenceType);
        Assert.Equal(partLine.Id, movement.ReferenceId);

        var history = Assert.Single(await db.RepairOrderStatusHistory.ToListAsync());
        Assert.Equal((int)RepairOrderStatus.InProgress, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.Completed, history.ToStatus);

        var audit = Assert.Single(await db.AuditLogs.ToListAsync());
        Assert.Equal("Completed", audit.Action);
        Assert.Contains("\"ReturnedQuantity\":2", audit.NewValues ?? string.Empty);
    }

    [Fact]
    public async Task CompleteAsync_BlocksWhenApprovedPartsAreNotFullyIssued()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimate.Estimate,
            status: (int)RepairOrderLineStatus.Approved);
        var partLine = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 2,
            status: (int)RepairOrderLineStatus.Approved);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CompleteAsync(new CompleteRepairOrderRequest(
                seed.RepairOrder.Id,
                new[] { new CompleteRepairOrderLaborInput(labor.Id, 1m) },
                new[] { new CompleteRepairOrderPartInput(partLine.Id, 0) },
                null)));

        Assert.Contains("Issue the remaining parts first", exception.Message);
    }

    [Fact]
    public async Task CompleteAsync_BlocksRolesOutsideServiceAdvisorAndBranchManager()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var service = CreateService(database, seed, RoleNames.Administrator);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.CompleteAsync(new CompleteRepairOrderRequest(
                seed.RepairOrder.Id,
                Array.Empty<CompleteRepairOrderLaborInput>(),
                Array.Empty<CompleteRepairOrderPartInput>(),
                null)));
    }

    private static RepairOrderService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string? roleName = RoleNames.ServiceAdvisor)
    {
        var currentUser = Seed.CurrentUser(seed, roleName);
        return new RepairOrderService(
            database.CreateFactory(),
            new FakeDocumentNumberService(),
            currentUser,
            new StatusWorkflowService(database.CreateFactory(), currentUser),
            new StockService(database.CreateFactory(), currentUser));
    }

    private static async Task<PartEntity> AddCatalogPartAsync(
        AppDbContext db,
        int branchId,
        int quantityOnHand)
    {
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = $"PART-{token[..8]}",
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = "Brake pad set",
            Description = "Test part",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = 100m,
            SellingPrice = 150m
        };
        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.Add(new PartStock
        {
            PartId = part.Id,
            BranchId = branchId,
            QuantityOnHand = quantityOnHand,
            ReorderLevel = 1
        });
        await db.SaveChangesAsync();

        return part;
    }

    private static async Task<Technician> AddTechnicianAsync(
        AppDbContext db,
        int branchId,
        TechnicianStatus status = TechnicianStatus.Active)
    {
        var technician = new Technician
        {
            BranchId = branchId,
            TechnicianNo = $"TECH-{Guid.NewGuid():N}",
            FirstName = "Test",
            LastName = "Technician",
            ContactNumber = "555-0400",
            Specialization = "General",
            DateHired = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = status
        };
        db.Technicians.Add(technician);
        await db.SaveChangesAsync();
        return technician;
    }
}
