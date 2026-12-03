using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;

namespace AutoServe.Tests;

public sealed class StatusWorkflowTests
{
    [Fact]
    public async Task Administrator_IsBlockedBeforeAnyRepairOrderIsLoaded()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var currentUser = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Administrator
        };
        var service = new StatusWorkflowService(database.CreateFactory(), currentUser);

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ChangeStatusAsync(
                db,
                new ChangeRepairOrderStatusRequest(
                    seed.RepairOrder.Id,
                    RepairOrderStatus.Diagnosing,
                    "test")));

        Assert.Contains(RoleNames.Administrator, exception.Message);
        Assert.Contains("cannot change repair order statuses", exception.Message);
    }

    [Fact]
    public async Task Cashier_IsBlockedFromOperationalTransition()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.PendingInspection);
        var currentUser = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Cashier
        };
        var service = new StatusWorkflowService(database.CreateFactory(), currentUser);

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ChangeStatusAsync(
                db,
                new ChangeRepairOrderStatusRequest(
                    seed.RepairOrder.Id,
                    RepairOrderStatus.Diagnosing,
                    "test")));

        Assert.Contains(RoleNames.Cashier, exception.Message);
        Assert.Contains("cannot move a repair order", exception.Message);
        Assert.Equal((int)RepairOrderStatus.PendingInspection, seed.RepairOrder.Status);
    }

    [Fact]
    public async Task ServiceAdvisor_CanApplyAllowedTransition()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.PendingInspection);
        var currentUser = Seed.CurrentUser(seed);
        var service = new StatusWorkflowService(database.CreateFactory(), currentUser);

        await service.ChangeStatusAsync(
            db,
            new ChangeRepairOrderStatusRequest(
                seed.RepairOrder.Id,
                RepairOrderStatus.Diagnosing,
                null));

        Assert.Equal((int)RepairOrderStatus.Diagnosing, seed.RepairOrder.Status);
    }

    [Fact]
    public async Task Week3Transitions_UseEstimateSentAndOnHold()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.AwaitingEstimate);
        var currentUser = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.BranchManager
        };
        var service = new StatusWorkflowService(database.CreateFactory(), currentUser);

        var toEstimateSent = await service.ChangeStatusAsync(
            db,
            new ChangeRepairOrderStatusRequest(
                seed.RepairOrder.Id,
                RepairOrderStatus.EstimateSent,
                null));
        Assert.Equal((int)RepairOrderStatus.EstimateSent, toEstimateSent.Status);

        var toOnHold = await service.ChangeStatusAsync(
            db,
            new ChangeRepairOrderStatusRequest(
                seed.RepairOrder.Id,
                RepairOrderStatus.OnHold,
                "Customer needs time."));
        Assert.Equal((int)RepairOrderStatus.OnHold, toOnHold.Status);

        var allowed = service.GetTransitionsFrom(RepairOrderStatus.Diagnosing)
            .Select(transition => transition.To)
            .ToList();
        Assert.Contains(RepairOrderStatus.AwaitingEstimate, allowed);
        Assert.DoesNotContain(RepairOrderStatus.EstimateSent, allowed);
        Assert.All(
            service.GetTransitionsFrom(RepairOrderStatus.EstimateSent),
            transition => Assert.NotEqual(RepairOrderStatus.InProgress, transition.To));
    }

    [Fact]
    public async Task RevisionTransitions_AreAllowedFromOpenEstimatesAndWork()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var service = new StatusWorkflowService(database.CreateFactory(), Seed.CurrentUser(seed));

        foreach (var from in new[]
        {
            RepairOrderStatus.Approved,
            RepairOrderStatus.InProgress,
            RepairOrderStatus.OnHold
        })
        {
            Assert.Contains(
                service.GetTransitionsFrom(from),
                transition =>
                    transition.To == RepairOrderStatus.AwaitingEstimate &&
                    transition.AllowsRole(RoleNames.ServiceAdvisor));
        }
    }

    [Fact]
    public async Task Declined_RequiresAReasonAndIsFinal()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.EstimateSent);
        var service = new StatusWorkflowService(database.CreateFactory(), Seed.CurrentUser(seed));

        var missingReason = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ChangeStatusAsync(
                db,
                new ChangeRepairOrderStatusRequest(
                    seed.RepairOrder.Id,
                    RepairOrderStatus.Declined,
                    "   ")));
        Assert.Contains("reason for declining this estimate", missingReason.Message);

        var declined = await service.ChangeStatusAsync(
            db,
            new ChangeRepairOrderStatusRequest(
                seed.RepairOrder.Id,
                RepairOrderStatus.Declined,
                "Customer chose another shop."));
        Assert.Equal((int)RepairOrderStatus.Declined, declined.Status);

        var finalMove = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ChangeStatusAsync(
                db,
                new ChangeRepairOrderStatusRequest(
                    seed.RepairOrder.Id,
                    RepairOrderStatus.AwaitingEstimate,
                    null)));
        Assert.Contains("final status", finalMove.Message);
    }

    [Fact]
    public async Task Cancelled_RequiresAReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var service = new StatusWorkflowService(database.CreateFactory(), Seed.CurrentUser(seed));

        var missingReason = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ChangeStatusAsync(
                db,
                new ChangeRepairOrderStatusRequest(
                    seed.RepairOrder.Id,
                    RepairOrderStatus.Cancelled,
                    null)));
        Assert.Contains("reason for cancelling this repair order", missingReason.Message);

        var cancelled = await service.ChangeStatusAsync(
            db,
            new ChangeRepairOrderStatusRequest(
                seed.RepairOrder.Id,
                RepairOrderStatus.Cancelled,
                "Customer requested cancellation."));
        Assert.Equal((int)RepairOrderStatus.Cancelled, cancelled.Status);
        Assert.Equal("Customer requested cancellation.", cancelled.CancelReason);
    }
}
