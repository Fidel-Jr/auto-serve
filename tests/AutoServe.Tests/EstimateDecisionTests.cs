using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class EstimateDecisionTests
{
    [Fact]
    public async Task PartialApproval_RecordsLineStatusesButKeepsStoredTotals()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            laborSubtotal: 100m,
            partsSubtotal: 50m,
            vatRate: 12m,
            vatAmount: 18m,
            total: 168m);
        var firstLabor = await Seed.AddLaborLineAsync(
            db, seed, estimateSeed.Estimate, hours: 1m, lineTotal: 60m, description: "Approved labor");
        var secondLabor = await Seed.AddLaborLineAsync(
            db, seed, estimateSeed.Estimate, hours: 1m, lineTotal: 40m, description: "Declined labor");
        var part = await Seed.AddPartLineAsync(
            db, seed, estimateSeed.Estimate, quantity: 1, lineTotal: 50m, description: "Approved part");
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(
            database, Seed.CurrentUser(seed), statusWorkflow: workflow);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            "partially approved",
            new[]
            {
                new EstimateLineDecisionInput(firstLabor.Id, (int)RepairOrderLineStatus.Approved),
                new EstimateLineDecisionInput(secondLabor.Id, (int)RepairOrderLineStatus.Declined)
            },
            new[] { new EstimateLineDecisionInput(part.Id, (int)RepairOrderLineStatus.Approved) },
            null,
            null,
            null,
            "Declined one labor line."));

        await db.Entry(estimateSeed.Estimate).ReloadAsync();
        await db.Entry(firstLabor).ReloadAsync();
        await db.Entry(secondLabor).ReloadAsync();
        await db.Entry(part).ReloadAsync();

        Assert.Equal((int)EstimateStatus.PartiallyApproved, estimateSeed.Estimate.Status);
        Assert.Equal((int)RepairOrderLineStatus.Approved, firstLabor.Status);
        Assert.Equal((int)RepairOrderLineStatus.Declined, secondLabor.Status);
        Assert.Equal((int)RepairOrderLineStatus.Approved, part.Status);
        Assert.Equal(100m, estimateSeed.Estimate.LaborSubtotal);
        Assert.Equal(50m, estimateSeed.Estimate.PartsSubtotal);
        Assert.Equal(18m, estimateSeed.Estimate.VatAmount);
        Assert.Equal(168m, estimateSeed.Estimate.TotalAmount);

        var approval = Assert.Single(await db.EstimateApprovals.ToListAsync());
        Assert.Equal(EstimateDecision.PartiallyApproved, approval.Decision);

        var workflowCall = Assert.Single(workflow.Calls);
        Assert.Equal(RepairOrderStatus.Approved, workflowCall.ToStatus);
    }

    [Fact]
    public async Task PartialApproval_RequiresAtLeastOneApprovedLine()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var firstLabor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate);
        var secondLabor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
                seed.RepairOrder.Id,
                EstimateDecision.PartiallyApproved,
                new[]
                {
                    new EstimateLineDecisionInput(firstLabor.Id, (int)RepairOrderLineStatus.Declined),
                    new EstimateLineDecisionInput(secondLabor.Id, (int)RepairOrderLineStatus.Declined)
                },
                Array.Empty<EstimateLineDecisionInput>(),
                null,
                null,
                null,
                null)));

        Assert.Contains("at least one approved line", exception.Message);
    }

    [Fact]
    public async Task Approved_SetsEveryLineApprovedAndUpdatesEstimateAndRepairOrder()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Declined);
        var part = await Seed.AddPartLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Pending);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            EstimateDecision.Approved,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            null,
            null,
            null,
            null));

        await db.Entry(estimateSeed.Estimate).ReloadAsync();
        await db.Entry(labor).ReloadAsync();
        await db.Entry(part).ReloadAsync();

        Assert.Equal((int)RepairOrderLineStatus.Approved, labor.Status);
        Assert.Equal((int)RepairOrderLineStatus.Approved, part.Status);
        Assert.Equal((int)EstimateStatus.Approved, estimateSeed.Estimate.Status);
        Assert.Equal(RepairOrderStatus.Approved, Assert.Single(workflow.Calls).ToStatus);
    }

    [Fact]
    public async Task Declined_SetsEveryLineDeclinedAndUpdatesEstimateAndRepairOrder()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Approved);
        var part = await Seed.AddPartLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Pending);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            EstimateDecision.Declined,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            null,
            null,
            null,
            "Customer chose another shop."));

        await db.Entry(estimateSeed.Estimate).ReloadAsync();
        await db.Entry(labor).ReloadAsync();
        await db.Entry(part).ReloadAsync();

        Assert.Equal((int)RepairOrderLineStatus.Declined, labor.Status);
        Assert.Equal((int)RepairOrderLineStatus.Declined, part.Status);
        Assert.Equal((int)EstimateStatus.Declined, estimateSeed.Estimate.Status);
        Assert.Equal(RepairOrderStatus.Declined, Assert.Single(workflow.Calls).ToStatus);
    }

    [Fact]
    public async Task NeedsTime_SetsEveryLinePendingAndUpdatesEstimateAndRepairOrder()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Approved);
        var part = await Seed.AddPartLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            status: (int)RepairOrderLineStatus.Declined);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            EstimateDecision.NeedsTime,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            null,
            null,
            null,
            "Customer will call back.",
            DateTime.UtcNow.Date.AddDays(3)));

        await db.Entry(estimateSeed.Estimate).ReloadAsync();
        await db.Entry(labor).ReloadAsync();
        await db.Entry(part).ReloadAsync();

        Assert.Equal((int)RepairOrderLineStatus.Pending, labor.Status);
        Assert.Equal((int)RepairOrderLineStatus.Pending, part.Status);
        Assert.Equal((int)EstimateStatus.NeedsTime, estimateSeed.Estimate.Status);
        Assert.Equal(RepairOrderStatus.OnHold, Assert.Single(workflow.Calls).ToStatus);
    }

    [Fact]
    public async Task Declined_RequiresRemarksAndMovesRepairOrderToDeclined()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
                seed.RepairOrder.Id,
                EstimateDecision.Declined,
                Array.Empty<EstimateLineDecisionInput>(),
                Array.Empty<EstimateLineDecisionInput>(),
                null,
                null,
                null,
                "   ")));
        Assert.Contains("reason for declining", exception.Message);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            EstimateDecision.Declined,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            null,
            null,
            null,
            "Customer chose another shop."));

        Assert.Equal(RepairOrderStatus.Declined, Assert.Single(workflow.Calls).ToStatus);
        Assert.Equal(
            EstimateDecision.Declined,
            Assert.Single(await db.EstimateApprovals.ToListAsync()).Decision);
    }

    [Fact]
    public async Task NeedsTime_StoresFollowUpDateAndMovesRepairOrderToOnHold()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);
        var followUpDate = DateTime.UtcNow.Date.AddDays(5);

        var missingDate = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
                seed.RepairOrder.Id,
                EstimateDecision.NeedsTime,
                Array.Empty<EstimateLineDecisionInput>(),
                Array.Empty<EstimateLineDecisionInput>(),
                null,
                null,
                null,
                null,
                null)));
        Assert.Contains("follow-up date", missingDate.Message);

        await service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            seed.RepairOrder.Id,
            EstimateDecision.NeedsTime,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            null,
            null,
            null,
            "Customer will call back.",
            followUpDate));

        var approval = Assert.Single(await db.EstimateApprovals.ToListAsync());
        Assert.Equal(EstimateDecision.NeedsTime, approval.Decision);
        Assert.Equal(followUpDate, approval.FollowUpDate);
        var workflowCall = Assert.Single(workflow.Calls);
        Assert.Equal(RepairOrderStatus.OnHold, workflowCall.ToStatus);
        Assert.Contains(followUpDate.ToString("yyyy-MM-dd"), workflowCall.Remarks ?? string.Empty);
    }

    [Fact]
    public async Task NeedsTime_RejectsPastFollowUpDate()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
                seed.RepairOrder.Id,
                EstimateDecision.NeedsTime,
                Array.Empty<EstimateLineDecisionInput>(),
                Array.Empty<EstimateLineDecisionInput>(),
                null,
                null,
                null,
                null,
                DateTime.UtcNow.Date.AddDays(-1))));

        Assert.Contains("cannot be in the past", exception.Message);
    }

    [Fact]
    public async Task CompanyApprover_NameRoleAndEligibleContactAreRequired()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            customerType: AutoServe.Entities.Customer.CustomerType.Company);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var eligibleContact = await Seed.AddContactAsync(db, seed, "Eligible Approver");
        var ineligibleContact = await Seed.AddContactAsync(
            db, seed, "Ineligible Approver", canApproveRepairs: false);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecordAsync(service, seed.RepairOrder.Id, null, "Manager", eligibleContact.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecordAsync(service, seed.RepairOrder.Id, "Approver", null, eligibleContact.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecordAsync(service, seed.RepairOrder.Id, "Approver", "Manager", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecordAsync(service, seed.RepairOrder.Id, "Approver", "Manager", ineligibleContact.Id));

        Assert.Empty(await db.EstimateApprovals.ToListAsync());

        await RecordAsync(service, seed.RepairOrder.Id, "Approver", "Manager", eligibleContact.Id);

        var approval = Assert.Single(await db.EstimateApprovals.ToListAsync());
        Assert.Equal("Approver", approval.ApprovedByName);
        Assert.Equal("Manager", approval.ApprovedByRole);
        Assert.Equal(eligibleContact.Id, approval.ContactId);
        Assert.Equal(seed.User.Id, approval.RecordedBy);
    }

    [Fact]
    public async Task PartialApproval_RejectsDuplicateLineAnswers()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
                seed.RepairOrder.Id,
                EstimateDecision.PartiallyApproved,
                new[]
                {
                    new EstimateLineDecisionInput(labor.Id, (int)RepairOrderLineStatus.Approved),
                    new EstimateLineDecisionInput(labor.Id, (int)RepairOrderLineStatus.Declined)
                },
                Array.Empty<EstimateLineDecisionInput>(),
                null,
                null,
                null,
                null)));

        Assert.Contains("more than one customer answer", exception.Message);
        Assert.Empty(await db.EstimateApprovals.ToListAsync());
    }

    private static Task RecordAsync(
        EstimateService service,
        int repairOrderId,
        string? name,
        string? role,
        int? contactId) =>
        service.RecordDecisionAsync(new RecordEstimateDecisionRequest(
            repairOrderId,
            EstimateDecision.Approved,
            Array.Empty<EstimateLineDecisionInput>(),
            Array.Empty<EstimateLineDecisionInput>(),
            name,
            role,
            contactId,
            null));
}
