using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Service;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class EstimatePricingTests
{
    [Fact]
    public async Task SaveDraft_CalculatesLineTotalsVatAndTotal()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            0m,
            new[] { new EstimateLinePriceInput(labor.Id, 100m) },
            new[] { new EstimateLinePriceInput(part.Id, 20m) }));

        Assert.Equal(0, result.NeedsPricingCount);
        Assert.False(result.DiscountApprovalRequested);
        Assert.Equal(250m, result.Estimate.LaborSubtotal);
        Assert.Equal(60m, result.Estimate.PartsSubtotal);
        Assert.Equal(12m, result.Estimate.VatRate);
        Assert.Equal(37.20m, result.Estimate.VatAmount);
        Assert.Equal(347.20m, result.Estimate.TotalAmount);
    }

    [Fact]
    public async Task SaveDraft_AppliesAllowedDiscountBeforeVat()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            10m,
            new[] { new EstimateLinePriceInput(labor.Id, 100m) },
            new[] { new EstimateLinePriceInput(part.Id, 20m) },
            "Courtesy adjustment"));

        Assert.Equal(10m, result.Estimate.DiscountAmount);
        Assert.Equal("Courtesy adjustment", result.Estimate.DiscountReason);
        Assert.Equal(36m, result.Estimate.VatAmount);
        Assert.Equal(336m, result.Estimate.TotalAmount);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task SaveDraft_DiscountAtThreshold_DoesNotRequestApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            31m,
            new[] { new EstimateLinePriceInput(labor.Id, 100m) },
            new[] { new EstimateLinePriceInput(part.Id, 20m) },
            "Loyalty discount"));

        Assert.False(result.DiscountApprovalRequested);
        Assert.Equal(31m, result.Estimate.DiscountAmount);
        Assert.Equal(33.48m, result.Estimate.VatAmount);
        Assert.Equal(312.48m, result.Estimate.TotalAmount);
        Assert.Empty(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task SaveDraft_DiscountOverThreshold_AppliesDiscountAndRequestsApproval()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));
        var request = new SaveEstimateRequest(
            seed.RepairOrder.Id,
            31.01m,
            new[] { new EstimateLinePriceInput(labor.Id, 100m) },
            new[] { new EstimateLinePriceInput(part.Id, 20m) },
            "Manager-approved courtesy");

        var result = await service.SaveDraftAsync(request);

        Assert.True(result.DiscountApprovalRequested);
        Assert.Contains("Branch Manager", result.Message);
        Assert.Equal(31.01m, result.Estimate.DiscountAmount);
        Assert.Equal(33.48m, result.Estimate.VatAmount);
        Assert.Equal(312.47m, result.Estimate.TotalAmount);

        var approval = Assert.Single(await db.ApprovalRequests.ToListAsync());
        Assert.Equal(31.01m, approval.Amount);
        Assert.Equal("Large discount", approval.Reason);
        Assert.Equal(ApprovalRequestTypes.EstimateDiscount, approval.RequestType);
        Assert.Equal(ApprovalReferenceTypes.Estimate, approval.ReferenceType);
        Assert.Equal(ApprovalRequestStatus.Pending, approval.Status);
        Assert.Equal(estimateSeed.Estimate.Id, approval.ReferenceId);

        await service.SaveDraftAsync(request);

        Assert.Single(await db.ApprovalRequests.ToListAsync());
    }

    [Fact]
    public async Task SaveDraft_RequiresDiscountReasonWhenDiscountIsEntered()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveDraftAsync(new SaveEstimateRequest(
                seed.RepairOrder.Id,
                10m,
                new[] { new EstimateLinePriceInput(labor.Id, 100m) },
                Array.Empty<EstimateLinePriceInput>(),
                "   ")));

        Assert.Contains("reason for the discount", exception.Message);
    }

    [Fact]
    public async Task SaveDraft_LineEdits_AddUpdateAndRemoveLines()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            0m,
            Array.Empty<EstimateLinePriceInput>(),
            Array.Empty<EstimateLinePriceInput>(),
            null,
            new[]
            {
                new EstimateLineInput(
                    labor.Id,
                    true,
                    "Updated diagnosis",
                    true,
                    3m,
                    120m,
                    (int)RepairOrderLineStatus.Approved,
                    false),
                new EstimateLineInput(
                    0,
                    true,
                    "Additional repair",
                    true,
                    1m,
                    50m,
                    (int)RepairOrderLineStatus.Pending,
                    false),
                new EstimateLineInput(
                    part.Id,
                    false,
                    "Removed part",
                    true,
                    3m,
                    20m,
                    (int)RepairOrderLineStatus.Pending,
                    true)
            }));

        Assert.Equal(0, result.NeedsPricingCount);
        Assert.Equal(410m, result.Estimate.LaborSubtotal);
        Assert.Equal(0m, result.Estimate.PartsSubtotal);
        Assert.Equal(49.20m, result.Estimate.VatAmount);
        Assert.Equal(459.20m, result.Estimate.TotalAmount);

        var laborLines = await db.RepairOrderLabor
            .AsNoTracking()
            .Where(line => line.EstimateId == estimateSeed.Estimate.Id && !line.IsDeleted)
            .ToListAsync();
        Assert.Equal(2, laborLines.Count);
        Assert.Contains(laborLines, line => line.Description == "Updated diagnosis" && line.EstimatedHours == 3m);
        Assert.Contains(laborLines, line => line.Description == "Additional repair" && line.LaborRate == 50m);

        var removedPart = await db.RepairOrderParts
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstAsync(line => line.Id == part.Id);
        Assert.True(removedPart.IsDeleted);
    }

    [Fact]
    public async Task Send_BlocksOverThresholdDiscountUntilBranchManagerApproves()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.AwaitingEstimate);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var labor = await Seed.AddLaborLineAsync(db, seed, estimateSeed.Estimate, hours: 2.5m);
        var part = await Seed.AddPartLineAsync(db, seed, estimateSeed.Estimate, quantity: 3);
        var workflow = new FakeStatusWorkflowService();
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed), statusWorkflow: workflow);
        var request = new SaveEstimateRequest(
            seed.RepairOrder.Id,
            31.01m,
            new[] { new EstimateLinePriceInput(labor.Id, 100m) },
            new[] { new EstimateLinePriceInput(part.Id, 20m) },
            "Manager-approved courtesy");

        await service.SaveDraftAsync(request);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SendAsync(request));
        Assert.Contains("Branch Manager approval", exception.Message);

        var approval = Assert.Single(await db.ApprovalRequests.ToListAsync());
        approval.Status = ApprovalRequestStatus.Approved;
        approval.DecidedBy = seed.User.Id;
        seed.Role.Name = RoleNames.BranchManager;
        await db.SaveChangesAsync();

        var sent = await service.SendAsync(request);

        Assert.Equal((int)EstimateStatus.Sent, sent.Status);
        Assert.Equal(RepairOrderStatus.EstimateSent, Assert.Single(workflow.Calls).ToStatus);
    }

    [Fact]
    public async Task SaveDraft_PreservesOverriddenCatalogPrices()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var (catalogService, catalogPart) = await AddCatalogAsync(db);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            hours: 2m,
            isCustom: false,
            serviceId: catalogService.Id);
        var part = await Seed.AddPartLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            quantity: 2,
            isSpecialOrder: false,
            partId: catalogPart.Id);
        var repairOrders = new FakeRepairOrderService
        {
            JobCardHandler = (_, _) => Task.FromResult<RepairOrderJobCard?>(Seed.CreateJobCard(seed))
        };
        var service = Seed.CreateEstimateService(
            database,
            Seed.CurrentUser(seed),
            repairOrders: repairOrders);

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            0m,
            new[] { new EstimateLinePriceInput(labor.Id, 125m) },
            new[] { new EstimateLinePriceInput(part.Id, 75m) }));

        Assert.Equal(0, result.NeedsPricingCount);
        Assert.Equal(250m, result.Estimate.LaborSubtotal);
        Assert.Equal(150m, result.Estimate.PartsSubtotal);

        var context = await service.GetContextAsync(seed.RepairOrder.Id);
        Assert.NotNull(context);

        var laborView = Assert.Single(context!.LaborLines);
        Assert.Equal(catalogService.Id, laborView.ServiceId);
        Assert.Equal(100m, laborView.CatalogPrice);
        Assert.Equal(125m, laborView.UnitPrice);
        Assert.Equal(250m, laborView.LineTotal);

        var partView = Assert.Single(context.PartLines);
        Assert.Equal(catalogPart.Id, partView.PartId);
        Assert.Equal(50m, partView.CatalogPrice);
        Assert.Equal(75m, partView.UnitPrice);
        Assert.Equal(150m, partView.LineTotal);
    }

    [Fact]
    public async Task SaveDraft_CatalogLineWithBlankPrice_StillNeedsPricing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var estimateSeed = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Draft);
        var (catalogService, _) = await AddCatalogAsync(db);
        var labor = await Seed.AddLaborLineAsync(
            db,
            seed,
            estimateSeed.Estimate,
            hours: 2m,
            isCustom: false,
            serviceId: catalogService.Id);
        var service = Seed.CreateEstimateService(database, Seed.CurrentUser(seed));

        var result = await service.SaveDraftAsync(new SaveEstimateRequest(
            seed.RepairOrder.Id,
            0m,
            new[] { new EstimateLinePriceInput(labor.Id, null) },
            Array.Empty<EstimateLinePriceInput>()));

        Assert.Equal(1, result.NeedsPricingCount);
        var stored = await db.RepairOrderLabor.AsNoTracking().SingleAsync(line => line.Id == labor.Id);
        Assert.Null(stored.LaborRate);
    }

    private static async Task<(Service Service, Part Part)> AddCatalogAsync(AppDbContext db)
    {
        var token = Guid.NewGuid().ToString("N");
        var catalogService = new Service
        {
            ServiceCode = $"SVC-{token[..8]}",
            Category = new ServiceCategory { Name = $"Service category {token}", Description = "Test" },
            Name = "Catalog service",
            Description = "Catalog service description",
            StandardHours = 1.5m,
            LaborRate = 100m
        };
        var catalogPart = new Part
        {
            PartNo = $"PART-{token[..8]}",
            Category = new PartCategory { Name = $"Part category {token}", Description = "Test" },
            Name = "Catalog part",
            Description = "Catalog part description",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = 40m,
            SellingPrice = 50m
        };

        db.Services.Add(catalogService);
        db.Parts.Add(catalogPart);
        await db.SaveChangesAsync();

        return (catalogService, catalogPart);
    }
}
