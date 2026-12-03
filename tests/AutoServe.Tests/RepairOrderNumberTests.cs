using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Documents;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class RepairOrderNumberTests
{
    [Fact]
    public async Task DuplicateRoNumber_InSameBranch_IsRejected()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        db.RepairOrders.Add(new RepairOrder
        {
            BranchId = seed.Branch.Id,
            RoNumber = seed.RepairOrder.RoNumber,
            CustomerId = seed.Customer.Id,
            VehicleId = seed.Vehicle.Id,
            CreatedBy = seed.User.Id,
            Complaint = "Duplicate",
            RequestedService = "Duplicate",
            Status = (int)RepairOrderStatus.PendingInspection
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicateRoNumber_AcrossBranches_IsRejectedByCurrentGlobalIndex()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var first = await Seed.CreateCoreAsync(db, branchCode: "MAIN");
        var second = await Seed.CreateCoreAsync(db, branchCode: "NORTH");

        second.RepairOrder.RoNumber = first.RepairOrder.RoNumber;

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task NextAsync_UsesSeparateBranchSequences()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var main = await Seed.CreateCoreAsync(db, branchCode: "MAIN");
        var north = await Seed.CreateCoreAsync(db, branchCode: "NORTH");
        var service = new DocumentNumberService(database.CreateFactory());

        var first = await service.NextAsync(db, DocumentTypes.RepairOrder, main.Branch.Id);
        await db.SaveChangesAsync();
        var second = await service.NextAsync(db, DocumentTypes.RepairOrder, north.Branch.Id);
        await db.SaveChangesAsync();
        var third = await service.NextAsync(db, DocumentTypes.RepairOrder, main.Branch.Id);
        await db.SaveChangesAsync();

        Assert.Equal("RO-MAIN-0001", first);
        Assert.Equal("RO-NORTH-0001", second);
        Assert.Equal("RO-MAIN-0002", third);
    }
}
