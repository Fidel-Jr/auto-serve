using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class EstimateVersioningTests
{
    [Fact]
    public async Task CreateRevision_AddsDraftVersionWithoutSupersedingCurrent()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        var current = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            estimateNo: "EST-TEST-0001",
            laborSubtotal: 100m,
            partsSubtotal: 50m,
            vatRate: 12m,
            vatAmount: 18m,
            total: 168m,
            notes: "Original note");
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            current.Estimate,
            hours: 2m,
            laborRate: 50m,
            lineTotal: 100m,
            status: (int)RepairOrderLineStatus.Approved);
        var part = await Seed.AddPartLineAsync(
            db,
            seed,
            current.Estimate,
            quantity: 5,
            unitPrice: 10m,
            lineTotal: 50m,
            status: (int)RepairOrderLineStatus.Pending);
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            documentNumbers: new FakeDocumentNumberService("EST-TEST-0002"),
            repairOrders: repairOrders,
            statusWorkflow: workflow);

        var context = await service.CreateRevisionAsync(seed.RepairOrder.Id, " Additional work ");

        await db.Entry(current.Estimate).ReloadAsync();
        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)EstimateStatus.Sent, current.Estimate.Status);
        Assert.Equal((int)RepairOrderStatus.EstimateSent, seed.RepairOrder.Status);
        Assert.Empty(workflow.Calls);

        var revision = Assert.Single(
            await db.Estimates.Where(estimate => estimate.EstimateNo == "EST-TEST-0002").ToListAsync());
        Assert.Equal(2, revision.VersionNo);
        Assert.Equal((int)EstimateStatus.Draft, revision.Status);
        Assert.Equal("Additional work", revision.RevisionReason);
        Assert.Equal("Original note", revision.Notes);
        Assert.Equal(100m, revision.LaborSubtotal);
        Assert.Equal(50m, revision.PartsSubtotal);
        Assert.Equal(0m, revision.DiscountAmount);
        Assert.Equal(12m, revision.VatRate);
        Assert.Equal(18m, revision.VatAmount);
        Assert.Equal(168m, revision.TotalAmount);

        var clonedLabor = Assert.Single(
            await db.RepairOrderLabor.Where(line => line.EstimateId == revision.Id).ToListAsync());
        Assert.Equal(labor.Description, clonedLabor.Description);
        Assert.Equal(labor.LineTotal, clonedLabor.LineTotal);
        Assert.Equal((int)RepairOrderLineStatus.Pending, clonedLabor.Status);

        var clonedPart = Assert.Single(
            await db.RepairOrderParts.Where(line => line.EstimateId == revision.Id).ToListAsync());
        Assert.Equal(part.Description, clonedPart.Description);
        Assert.Equal(part.LineTotal, clonedPart.LineTotal);
        Assert.Equal((int)RepairOrderLineStatus.Pending, clonedPart.Status);

        Assert.Contains(await db.AuditLogs.ToListAsync(), log => log.Action == "Revised");
        Assert.DoesNotContain(await db.AuditLogs.ToListAsync(), log => log.Action == "Superseded");
        Assert.Equal(2, context.Versions.Count);
    }

    [Fact]
    public async Task SendRevision_SupersedesPreviousEstimateAndReportsDiff()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        var current = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            estimateNo: "EST-TEST-0001",
            laborSubtotal: 100m,
            partsSubtotal: 50m,
            vatRate: 12m,
            vatAmount: 18m,
            total: 168m);
        await Seed.AddLaborLineAsync(
            db,
            seed,
            current.Estimate,
            hours: 2m,
            laborRate: 50m,
            lineTotal: 100m);
        await Seed.AddPartLineAsync(
            db,
            seed,
            current.Estimate,
            quantity: 5,
            unitPrice: 10m,
            lineTotal: 50m);
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            documentNumbers: new FakeDocumentNumberService("EST-TEST-0002"),
            repairOrders: repairOrders,
            statusWorkflow: workflow);

        var context = await service.CreateRevisionAsync(seed.RepairOrder.Id, "Additional work");
        var sent = await service.SendAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            0m,
            context.LaborLines.Select(line => new EstimateLinePriceInput(line.Id, line.IsCustomOrSpecial ? 100m : null)).ToList(),
            context.PartLines.Select(line => new EstimateLinePriceInput(line.Id, line.IsCustomOrSpecial ? 10m : null)).ToList(),
            null,
            context.LaborLines
                .Select(line => new EstimateLineInput(
                    line.Id,
                    true,
                    line.Description,
                    line.IsCustomOrSpecial,
                    line.Quantity,
                    line.IsCustomOrSpecial ? 100m : line.UnitPrice,
                    line.Status,
                    false))
                .Concat(context.PartLines.Select(line => new EstimateLineInput(
                    line.Id,
                    false,
                    line.Description,
                    line.IsCustomOrSpecial,
                    line.Quantity,
                    line.IsCustomOrSpecial ? 10m : line.UnitPrice,
                    line.Status,
                    false)))
                .ToList()));

        await db.Entry(current.Estimate).ReloadAsync();
        await db.Entry(seed.RepairOrder).ReloadAsync();
        Assert.Equal((int)EstimateStatus.Superseded, current.Estimate.Status);
        Assert.Equal((int)EstimateStatus.Sent, sent.Status);
        Assert.Equal((int)RepairOrderStatus.EstimateSent, seed.RepairOrder.Status);
        Assert.Empty(workflow.Calls);
        Assert.Contains(await db.AuditLogs.ToListAsync(), log => log.Action == "Superseded");
        Assert.Contains(
            await db.AuditLogs.ToListAsync(),
            log => log.Description == "Revised estimate (Version 2) sent");
        Assert.Contains(
            await db.RepairOrderStatusHistory.ToListAsync(),
            entry => entry.Remarks == "Revised estimate (Version 2) sent" && entry.FromStatus == null);

        var diff = await service.GetVersionDiffAsync(current.Estimate.Id, sent.Id);
        Assert.Equal(1, diff.FromVersion);
        Assert.Equal(2, diff.ToVersion);
        Assert.Contains(diff.Rows, row => row.ChangeType == "Price changed" && row.Target == "Test labor");
        Assert.Contains(diff.Rows, row => row.ChangeType == "Total changed" && row.Target == "Total");
    }

    [Fact]
    public async Task SendRevision_RejectsVersionWithNoChanges()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        var current = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            estimateNo: "EST-TEST-0001",
            laborSubtotal: 100m,
            partsSubtotal: 50m,
            vatRate: 12m,
            vatAmount: 18m,
            total: 168m);
        await Seed.AddLaborLineAsync(
            db,
            seed,
            current.Estimate,
            hours: 2m,
            laborRate: 50m,
            lineTotal: 100m);
        await Seed.AddPartLineAsync(
            db,
            seed,
            current.Estimate,
            quantity: 5,
            unitPrice: 10m,
            lineTotal: 50m);
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            documentNumbers: new FakeDocumentNumberService("EST-TEST-0002"),
            repairOrders: repairOrders);

        var context = await service.CreateRevisionAsync(seed.RepairOrder.Id, "Additional work");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendAsync(new SaveEstimateRequest(
                seed.RepairOrder.Id,
                0m,
                context.LaborLines.Select(line => new EstimateLinePriceInput(line.Id, line.UnitPrice)).ToList(),
                context.PartLines.Select(line => new EstimateLinePriceInput(line.Id, line.UnitPrice)).ToList(),
                null,
                context.LaborLines
                    .Select(line => new EstimateLineInput(
                        line.Id,
                        true,
                        line.Description,
                        line.IsCustomOrSpecial,
                        line.Quantity,
                        line.UnitPrice,
                        line.Status,
                        false))
                    .Concat(context.PartLines.Select(line => new EstimateLineInput(
                        line.Id,
                        false,
                        line.Description,
                        line.IsCustomOrSpecial,
                        line.Quantity,
                        line.UnitPrice,
                        line.Status,
                        false)))
                    .ToList())));

        Assert.Contains("Make at least one change from Version 1", exception.Message);

        var revision = await db.Estimates
            .AsNoTracking()
            .SingleAsync(estimate => estimate.VersionNo == 2);
        Assert.Equal((int)EstimateStatus.Draft, revision.Status);
    }

    [Fact]
    public async Task CreateRevision_RejectsBlankReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateRevisionAsync(seed.RepairOrder.Id, "   "));
    }

    [Fact]
    public async Task CreateRevision_RejectsSecondOpenDraft()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        await Seed.AddEstimateAsync(db, seed, EstimateStatus.Sent, estimateNo: "EST-TEST-0001");
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            documentNumbers: new FakeDocumentNumberService("EST-TEST-0002"),
            repairOrders: repairOrders);

        var context = await service.CreateRevisionAsync(seed.RepairOrder.Id, "Additional work");
        Assert.Equal((int)EstimateStatus.Draft, context.Estimate!.Status);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateRevisionAsync(seed.RepairOrder.Id, "More work"));

        Assert.Contains("open draft revision", exception.Message);
        Assert.Equal(
            2,
            await db.Estimates.CountAsync(estimate => estimate.RepairOrderId == seed.RepairOrder.Id));
    }

    [Fact]
    public async Task DiscardDraft_HidesRevisionAndKeepsSentVersion()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.EstimateSent);
        var current = await Seed.AddEstimateAsync(
            db,
            seed,
            EstimateStatus.Sent,
            estimateNo: "EST-TEST-0001",
            laborSubtotal: 100m,
            partsSubtotal: 50m,
            vatRate: 12m,
            vatAmount: 18m,
            total: 168m);
        await Seed.AddLaborLineAsync(db, seed, current.Estimate, hours: 2m, laborRate: 50m, lineTotal: 100m);
        await Seed.AddPartLineAsync(db, seed, current.Estimate, quantity: 5, unitPrice: 10m, lineTotal: 50m);
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            documentNumbers: new FakeDocumentNumberService("EST-TEST-0002"),
            repairOrders: repairOrders);

        var context = await service.CreateRevisionAsync(seed.RepairOrder.Id, "Additional work");
        Assert.Equal(2, context.Versions.Count);

        await service.DiscardDraftAsync(seed.RepairOrder.Id);

        var remaining = await db.Estimates
            .Where(estimate => estimate.RepairOrderId == seed.RepairOrder.Id)
            .ToListAsync();
        Assert.Equal(1, Assert.Single(remaining).VersionNo);

        var reloaded = await service.GetContextAsync(seed.RepairOrder.Id);
        Assert.NotNull(reloaded);
        Assert.Single(reloaded!.Versions);
        Assert.Contains(await db.AuditLogs.ToListAsync(), log => log.Action == "DiscardedDraft");

        var recreated = await service.CreateRevisionAsync(seed.RepairOrder.Id, "Try again");
        Assert.NotNull(recreated.Estimate);
        Assert.Equal(2, recreated.Estimate!.VersionNo);
        Assert.Equal(2, recreated.Versions.Count);
    }
}
