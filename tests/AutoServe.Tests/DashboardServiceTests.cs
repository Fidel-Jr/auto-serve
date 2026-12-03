using AutoServe.Entities;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Dashboard;
using AutoServe.Tests.Testing;

namespace AutoServe.Tests;

public sealed class DashboardServiceTests
{
    [Fact]
    public async Task GetFrontDesk_SummarisesOpenOrdersAndActivity()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent, total: 1200m);

        db.AuditLogs.Add(new AuditLog
        {
            BranchId = seed.Branch.Id,
            UserId = seed.User.Id,
            Action = "Sent",
            TableName = "Estimates",
            RecordId = 1,
            RecordLabel = "EST-TEST-0001",
            Description = "Estimate sent to the customer.",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new DashboardService(database.CreateFactory(), Seed.CurrentUser(seed));

        var dashboard = await service.GetFrontDeskAsync();

        Assert.Equal(1, dashboard.Stats.OpenRepairOrders);
        Assert.Equal(1, dashboard.Stats.WaitingForCustomer);
        Assert.Equal(1, dashboard.WaitingForCustomer.Total);
        Assert.Single(dashboard.WaitingForCustomer.Items);
        Assert.Equal(seed.RepairOrder.RoNumber, dashboard.WaitingForCustomer.Items[0].RoNumber);
        Assert.Contains(
            dashboard.OpenByStatus,
            bar => bar.Status == (int)RepairOrderStatus.EstimateSent && bar.Count == 1);
        Assert.Single(dashboard.TodayActivity);
    }
}
