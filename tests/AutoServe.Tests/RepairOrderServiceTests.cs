using AutoServe.Data;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Technician;
using AutoServe.Services.Documents;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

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

    private static RepairOrderService CreateService(
        SqliteTestDatabase database,
        SeedData seed)
    {
        var currentUser = Seed.CurrentUser(seed);
        return new RepairOrderService(
            database.CreateFactory(),
            new FakeDocumentNumberService(),
            currentUser,
            new StatusWorkflowService(database.CreateFactory(), currentUser));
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
