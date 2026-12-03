using AutoServe.Entities;
using AutoServe.Entities.Customer;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class EstimateQueueTests
{
    [Fact]
    public async Task Queue_ShowsNewestVersionAndListsOlderUnderSuperseded()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var current = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            versionNo: 1,
            estimateNo: "EST-TEST-0001",
            total: 100m);
        var revision = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Draft,
            versionNo: 2,
            estimateNo: "EST-TEST-0002",
            total: 120m);

        db.ApprovalRequests.Add(new ApprovalRequest
        {
            BranchId = seed.Branch.Id,
            RequestType = ApprovalRequestTypes.EstimateDiscount,
            ReferenceType = ApprovalReferenceTypes.Estimate,
            ReferenceId = revision.Estimate.Id,
            Amount = 50m,
            Reason = "Large discount",
            RequestedBy = seed.User.Id,
            Status = ApprovalRequestStatus.Pending
        });
        await db.SaveChangesAsync();

        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var context = await service.GetListContextAsync();

        Assert.Equal(1, context.TotalCount);
        Assert.Equal(1, context.Stats.Drafts);
        Assert.Equal(1, context.Stats.WaitingForManager);
        Assert.Equal(0, context.Stats.WaitingForCustomer);
        Assert.Equal(0, context.Stats.Answered);
        Assert.Equal(1, context.TabCounts[EstimateListTab.All]);
        Assert.Equal(1, context.TabCounts[EstimateListTab.Draft]);
        Assert.Equal(1, context.TabCounts[EstimateListTab.Superseded]);

        var all = await service.GetQueuePageAsync(
            new EstimateListFilter(null, EstimateListTab.All, 1, 10));
        var row = Assert.Single(all.Items);

        Assert.Equal("EST-TEST-0002", row.EstimateNo);
        Assert.Equal(2, row.VersionNo);
        Assert.True(row.HasPendingDiscountApproval);
        Assert.False(row.IsSuperseded);
        Assert.Equal(seed.Customer.Name, row.CustomerName);
        Assert.Equal(CustomerType.Individual, row.CustomerType);
        Assert.Equal(seed.Vehicle.PlateNumber, row.VehiclePlate);
        Assert.Equal(seed.Vehicle.Make, row.VehicleMake);
        Assert.Equal(seed.Vehicle.Model, row.VehicleModel);
        Assert.Equal(seed.Vehicle.ModelYear, row.VehicleModelYear);

        var superseded = await service.GetQueuePageAsync(
            new EstimateListFilter(null, EstimateListTab.Superseded, 1, 10));
        var old = Assert.Single(superseded.Items);
        Assert.Equal("EST-TEST-0001", old.EstimateNo);
        Assert.True(old.IsSuperseded);

        var search = await service.GetQueuePageAsync(
            new EstimateListFilter(seed.Vehicle.PlateNumber, EstimateListTab.All, 1, 10));
        Assert.Single(search.Items);
    }
}
