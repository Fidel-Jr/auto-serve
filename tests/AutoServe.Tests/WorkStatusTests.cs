using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Parts;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class WorkStatusTests
{
    [Fact]
    public async Task StartWorkAsync_MovesApprovedOrderToInProgress()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var service = CreateService(database, seed);

        await service.StartWorkAsync(seed.RepairOrder.Id);

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.InProgress, seed.RepairOrder.Status);

        var history = Assert.Single(await db.RepairOrderStatusHistory.ToListAsync());
        Assert.Equal((int)RepairOrderStatus.Approved, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.InProgress, history.ToStatus);
        Assert.Equal("Work started.", history.Remarks);
    }

    [Fact]
    public async Task StartWorkAsync_RejectsOrdersThatAreNotApproved()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.PendingInspection);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartWorkAsync(seed.RepairOrder.Id));

        Assert.Contains("not allowed", exception.Message);
        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.PendingInspection, seed.RepairOrder.Status);
    }

    [Fact]
    public async Task MarkAwaitingPartsAsync_RequiresAtLeastOneMissingLine()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MarkAwaitingPartsAsync(
                new MarkAwaitingPartsRequest(seed.RepairOrder.Id, Array.Empty<int>())));

        Assert.Contains("at least one missing part line", exception.Message);
        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.Approved, seed.RepairOrder.Status);
    }

    [Fact]
    public async Task MarkAwaitingPartsAsync_MovesOrderAndRecordsTheMissingLines()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var line = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 3,
            status: (int)RepairOrderLineStatus.Approved,
            description: "Brake pads");
        var service = CreateService(database, seed);

        await service.MarkAwaitingPartsAsync(
            new MarkAwaitingPartsRequest(seed.RepairOrder.Id, new[] { line.Id }));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.AwaitingParts, seed.RepairOrder.Status);

        var history = Assert.Single(await db.RepairOrderStatusHistory.ToListAsync());
        Assert.Equal((int)RepairOrderStatus.Approved, history.FromStatus);
        Assert.Equal((int)RepairOrderStatus.AwaitingParts, history.ToStatus);
        Assert.Contains("Brake pads x3", history.Remarks);
    }

    [Fact]
    public async Task MarkAwaitingPartsAsync_CanStartFromInProgress()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var line = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 1,
            status: (int)RepairOrderLineStatus.Approved);
        var service = CreateService(database, seed);

        await service.MarkAwaitingPartsAsync(
            new MarkAwaitingPartsRequest(seed.RepairOrder.Id, new[] { line.Id }));

        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.AwaitingParts, seed.RepairOrder.Status);
    }

    [Fact]
    public async Task MarkAwaitingPartsAsync_RejectsLinesThatAreNotApproved()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var line = await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            status: (int)RepairOrderLineStatus.Pending);
        var service = CreateService(database, seed);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MarkAwaitingPartsAsync(
                new MarkAwaitingPartsRequest(seed.RepairOrder.Id, new[] { line.Id })));

        Assert.Contains("customer-approved part lines", exception.Message);
        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)RepairOrderStatus.Approved, seed.RepairOrder.Status);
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
            new StatusWorkflowService(database.CreateFactory(), currentUser),
            new StockService(database.CreateFactory(), currentUser));
    }
}
