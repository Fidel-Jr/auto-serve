using AutoServe.Entities.RepairOrder;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class RepairOrderUpdatedAtTests
{
    [Fact]
    public async Task SaveChangesAsync_AutomaticallyUpdatesUpdatedAt_WhenEntityIsModified()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var originalUpdatedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE RepairOrders SET UpdatedAt = {originalUpdatedAt} WHERE Id = {seed.RepairOrder.Id}");

        await using var verifyDb = database.CreateContext();
        var order = await verifyDb.RepairOrders.SingleAsync(r => r.Id == seed.RepairOrder.Id);
        Assert.Equal(originalUpdatedAt, order.UpdatedAt);

        order.Complaint = "Updated customer complaint";
        await verifyDb.SaveChangesAsync();

        Assert.True(order.UpdatedAt > originalUpdatedAt);
    }
}
