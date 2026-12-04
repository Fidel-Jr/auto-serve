using AutoServe.Data;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using PartEntity = AutoServe.Entities.Part.Part;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class LowStockServiceTests
{
    [Fact]
    public async Task GetPageAsync_ReturnsOnlyActivePartsAtOrBelowReorderLevelForTheBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);
        var outOfStock = await AddPartAsync(db, "Spark plug", "PRT-0031", PartStatus.Active);
        var lowStock = await AddPartAsync(db, "Engine oil", "PRT-0003", PartStatus.Active);
        var healthy = await AddPartAsync(db, "Battery", "PRT-0040", PartStatus.Active);
        var noReorder = await AddPartAsync(db, "Wiper blade", "PRT-0024", PartStatus.Active);
        var inactive = await AddPartAsync(db, "Old filter", "PRT-0099", PartStatus.Inactive);

        await AddStockAsync(db, seed.Branch.Id, outOfStock, quantityOnHand: 0, reorderLevel: 8);
        await AddStockAsync(db, seed.Branch.Id, lowStock, quantityOnHand: 4, reorderLevel: 5);
        await AddStockAsync(db, seed.Branch.Id, healthy, quantityOnHand: 10, reorderLevel: 5);
        await AddStockAsync(db, seed.Branch.Id, noReorder, quantityOnHand: 0, reorderLevel: 0);
        await AddStockAsync(db, seed.Branch.Id, inactive, quantityOnHand: 0, reorderLevel: 5);

        var service = CreateService(database, seed, RoleNames.InventoryStaff);

        var page = await service.GetPageAsync(new LowStockFilter(
            Search: null,
            CategoryId: null,
            Status: LowStockStatusFilter.All,
            Page: 1,
            PageSize: 25));

        var rows = page.Groups.SelectMany(group => group.Items).ToList();

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(outOfStock.Id, rows[0].PartId);
        Assert.True(rows[0].IsOutOfStock);
        Assert.Equal(8, rows[0].Shortfall);
        Assert.Equal(16, rows[0].SuggestedQuantity);
        Assert.True(rows[0].CanRequestPurchase);
        Assert.Equal(lowStock.Id, rows[1].PartId);
        Assert.False(rows[1].IsOutOfStock);
        Assert.Equal(1, rows[1].Shortfall);
        Assert.Equal(6, rows[1].SuggestedQuantity);

        Assert.Equal(2, page.Summary.PartsToReorder);
        Assert.Equal(1, page.Summary.OutOfStock);
        Assert.Equal(1, page.Summary.LowStock);

        var outOnly = await service.GetPageAsync(new LowStockFilter(
            Search: null,
            CategoryId: null,
            Status: LowStockStatusFilter.OutOfStock,
            Page: 1,
            PageSize: 25));

        Assert.Single(outOnly.Groups.SelectMany(group => group.Items));
    }

    [Fact]
    public async Task GetPageAsync_ComputesOnOrderAndRepairDemandAndHidesCoveredRequests()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Approved);
        var supplier = await AddSupplierAsync(db);
        var covered = await AddPartAsync(db, "Front rotor", "PRT-0008", PartStatus.Active);
        var partiallyCovered = await AddPartAsync(db, "Brake pad", "PRT-0010", PartStatus.Active);

        await AddStockAsync(db, seed.Branch.Id, covered, quantityOnHand: 1, reorderLevel: 5);
        await AddStockAsync(db, seed.Branch.Id, partiallyCovered, quantityOnHand: 1, reorderLevel: 5);

        await AddPurchaseOrderAsync(
            db,
            seed,
            supplier,
            covered,
            quantity: 4,
            received: 0,
            PurchaseOrderStatus.Ordered,
            "PO-0005");
        await AddPurchaseOrderAsync(
            db,
            seed,
            supplier,
            partiallyCovered,
            quantity: 2,
            received: 0,
            PurchaseOrderStatus.PendingApproval,
            "PO-0006");

        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        await Seed.AddPartLineAsync(
            db,
            seed,
            estimate.Estimate,
            quantity: 3,
            partId: partiallyCovered.Id,
            status: (int)RepairOrderLineStatus.Approved,
            description: "Brake pad set");

        var service = CreateService(database, seed, RoleNames.InventoryStaff);

        var page = await service.GetPageAsync(new LowStockFilter(
            Search: null,
            CategoryId: null,
            Status: LowStockStatusFilter.All,
            Page: 1,
            PageSize: 25));

        var rows = page.Groups.SelectMany(group => group.Items).ToDictionary(row => row.PartId);

        var coveredRow = rows[covered.Id];
        Assert.Equal(4, coveredRow.OnOrderQuantity);
        Assert.Equal(4, coveredRow.Shortfall);
        Assert.True(coveredRow.IsCoveredByOrder);
        Assert.False(coveredRow.CanRequestPurchase);
        Assert.Equal("PO-0005", coveredRow.OnOrderLines.Single().PoNumber);

        var partialRow = rows[partiallyCovered.Id];
        Assert.Equal(2, partialRow.OnOrderQuantity);
        Assert.False(partialRow.IsCoveredByOrder);
        Assert.True(partialRow.CanRequestPurchase);
        Assert.Equal(3, partialRow.WaitingOnRepairOrders);
        Assert.Equal(2, page.Summary.OnOrder);
        Assert.Equal(3, page.Summary.NeededByRepairs);
    }

    [Fact]
    public async Task GetPageAsync_GroupsEveryBranchForAdministratorsWithoutRequestActions()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db, branchCode: "MAIN");
        var secondBranch = new BranchEntity
        {
            BranchCode = "NORTH",
            Name = "North branch",
            Address = "2 Test Street",
            ContactNumber = "555-0111",
            Status = BranchStatus.Active
        };
        db.Branches.Add(secondBranch);
        await db.SaveChangesAsync();

        var mainPart = await AddPartAsync(db, "Spark plug", "PRT-0031", PartStatus.Active);
        var northPart = await AddPartAsync(db, "Engine oil", "PRT-0003", PartStatus.Active);

        await AddStockAsync(db, seed.Branch.Id, mainPart, quantityOnHand: 0, reorderLevel: 8);
        await AddStockAsync(db, secondBranch.Id, northPart, quantityOnHand: 2, reorderLevel: 4);

        var service = CreateService(database, seed, RoleNames.Administrator);

        var page = await service.GetPageAsync(new LowStockFilter(
            Search: null,
            CategoryId: null,
            Status: LowStockStatusFilter.All,
            Page: 1,
            PageSize: 25));

        Assert.Equal(2, page.Groups.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.All(
            page.Groups.SelectMany(group => group.Items),
            row => Assert.False(row.CanRequestPurchase));
        Assert.Contains(page.Groups, group => group.BranchCode == "MAIN");
        Assert.Contains(page.Groups, group => group.BranchCode == "NORTH");
    }

    [Fact]
    public async Task GetDashboardAsync_ReturnsTopFiveByOutOfStockThenShortfall()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        for (var index = 0; index < 6; index++)
        {
            var part = await AddPartAsync(
                db,
                $"Part {index}",
                $"PRT-{index:D4}",
                PartStatus.Active);
            await AddStockAsync(
                db,
                seed.Branch.Id,
                part,
                quantityOnHand: index % 2,
                reorderLevel: 10 - index);
        }

        var service = CreateService(database, seed, RoleNames.InventoryStaff);

        var dashboard = await service.GetDashboardAsync();

        Assert.Equal(5, dashboard.TopRows.Count);
        Assert.Equal(6, dashboard.Summary.PartsToReorder);
        Assert.True(dashboard.TopRows[0].IsOutOfStock);
        Assert.True(dashboard.TopRows[0].Shortfall >= dashboard.TopRows[1].Shortfall);
    }

    private static LowStockService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string roleName)
    {
        var denied = roleName == RoleNames.Administrator
            ? Array.Empty<string>()
            : new[] { Permissions.BranchesViewAll };
        var currentUser = new FakeCurrentUser(denied)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = roleName
        };

        return new LowStockService(database.CreateFactory(), currentUser);
    }

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        string name,
        string partNo,
        PartStatus status)
    {
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = partNo,
            Category = new PartCategory
            {
                Name = $"Category {token[..6]}",
                Description = "Test category"
            },
            Name = name,
            Description = name,
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = 100m,
            SellingPrice = 150m,
            Status = status
        };

        db.Parts.Add(part);
        await db.SaveChangesAsync();
        return part;
    }

    private static async Task AddStockAsync(
        AppDbContext db,
        int branchId,
        PartEntity part,
        int quantityOnHand,
        int reorderLevel)
    {
        db.PartStocks.Add(new PartStock
        {
            PartId = part.Id,
            BranchId = branchId,
            QuantityOnHand = quantityOnHand,
            ReorderLevel = reorderLevel
        });
        await db.SaveChangesAsync();
    }

    private static async Task<Supplier> AddSupplierAsync(AppDbContext db)
    {
        var supplier = new Supplier
        {
            Name = $"Supplier {Guid.NewGuid():N}",
            ContactPerson = "Test Contact",
            ContactNumber = "555-0500",
            Email = "supplier@example.com",
            Address = "3 Test Street",
            Status = SupplierStatus.Active
        };

        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        return supplier;
    }

    private static async Task AddPurchaseOrderAsync(
        AppDbContext db,
        SeedData seed,
        Supplier supplier,
        PartEntity part,
        int quantity,
        int received,
        PurchaseOrderStatus status,
        string poNumber)
    {
        var now = DateTime.UtcNow;
        var order = new PurchaseOrder
        {
            BranchId = seed.Branch.Id,
            PoNumber = poNumber,
            SupplierId = supplier.Id,
            Status = (int)status,
            CreatedBy = seed.User.Id,
            TotalCost = quantity * part.CostPrice,
            CreatedAt = now,
            UpdatedAt = now
        };

        order.Items.Add(new PurchaseOrderItem
        {
            PartId = part.Id,
            Description = part.Name,
            QuantityOrdered = quantity,
            QuantityReceived = received,
            UnitCost = part.CostPrice,
            LineTotal = quantity * part.CostPrice,
            CreatedAt = now,
            UpdatedAt = now
        });

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync();
    }
}
