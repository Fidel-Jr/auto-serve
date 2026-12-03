using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Parts;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Tests;

public sealed class PurchaseRequestPreviewServiceTests
{
    [Fact]
    public async Task Preview_ReturnsPartStockSupplierAndSuggestedShortfall()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var supplier = await AddSupplierAsync(db);
        var part = await AddPartAsync(
            db, supplier.Id, stockOnHand: 3, reorderLevel: 5, branchId: seed.Branch.Id);
        var line = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 10, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);
        line.QuantityIssued = 4;
        await db.SaveChangesAsync();

        var service = CreateService(database, seed);

        var preview = await service.GetAsync(part.Id, line.Id, neededQuantity: 10);

        Assert.NotNull(preview);
        Assert.Equal(seed.Branch.Name, preview.BranchName);
        Assert.Equal(seed.Branch.BranchCode, preview.BranchCode);
        Assert.Equal(part.PartNo, preview.Part.PartNo);
        Assert.Equal("Preferred Supplier", preview.Part.PreferredSupplierName);
        Assert.Equal(3, preview.Part.BranchStock);
        Assert.Equal(5, preview.Part.ReorderLevel);
        Assert.Equal(3, preview.SuggestedQuantity);

        Assert.NotNull(preview.Line);
        Assert.Equal(seed.RepairOrder.RoNumber, preview.Line.RoNumber);
        Assert.Equal(seed.Customer.Name, preview.Line.CustomerName);
        Assert.Equal(seed.Vehicle.PlateNumber, preview.Line.VehiclePlate);
        Assert.Equal(10, preview.Line.QuantityNeeded);
        Assert.Equal(4, preview.Line.QuantityIssued);
        Assert.Equal(6, preview.Line.QuantityRemaining);
    }

    [Fact]
    public async Task Preview_ReturnsNullForMissingPart()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var service = CreateService(database, seed);

        Assert.Null(await service.GetAsync(0));
        Assert.Null(await service.GetAsync(999_999));
    }

    [Fact]
    public async Task Preview_DoesNotUseALineFromAnotherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var mainSeed = await Seed.CreateCoreAsync(db);
        var otherSeed = await Seed.CreateCoreAsync(
            db, repairOrderStatus: RepairOrderStatus.InProgress, branchCode: "NORTH");
        var estimate = await Seed.AddEstimateAsync(db, otherSeed, EstimateStatus.Approved);
        var part = await AddPartAsync(
            db, supplierId: null, stockOnHand: 2, reorderLevel: 2, branchId: mainSeed.Branch.Id);
        var otherLine = await Seed.AddPartLineAsync(
            db, otherSeed, estimate.Estimate, quantity: 8, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, mainSeed);

        var preview = await service.GetAsync(part.Id, otherLine.Id, neededQuantity: 8);

        Assert.NotNull(preview);
        Assert.Null(preview.Line);
        Assert.Equal(2, preview.Part.BranchStock);
        Assert.Equal(6, preview.SuggestedQuantity);
    }

    [Fact]
    public async Task Preview_SuggestsAtLeastOneWhenStockCoversTheNeed()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.InProgress);
        var estimate = await Seed.AddEstimateAsync(db, seed, EstimateStatus.Approved);
        var part = await AddPartAsync(
            db, supplierId: null, stockOnHand: 50, reorderLevel: 5, branchId: seed.Branch.Id);
        var line = await Seed.AddPartLineAsync(
            db, seed, estimate.Estimate, quantity: 2, isSpecialOrder: false,
            partId: part.Id, status: (int)RepairOrderLineStatus.Approved);

        var service = CreateService(database, seed);

        var preview = await service.GetAsync(part.Id, line.Id);

        Assert.NotNull(preview);
        Assert.Equal(1, preview.SuggestedQuantity);
    }

    [Theory]
    [InlineData(RoleNames.ServiceAdvisor)]
    [InlineData(RoleNames.Administrator)]
    [InlineData(RoleNames.Cashier)]
    public async Task Preview_IsBlockedForRolesThatCannotRequestPurchases(string roleName)
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var part = await AddPartAsync(
            db, supplierId: null, stockOnHand: 0, reorderLevel: 0, branchId: seed.Branch.Id);
        var service = CreateService(database, seed, roleName);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(part.Id));
    }

    private static PurchaseRequestPreviewService CreateService(
        SqliteTestDatabase database,
        SeedData seed,
        string roleName = RoleNames.InventoryStaff)
    {
        var currentUser = new FakeCurrentUser
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = roleName
        };

        return new PurchaseRequestPreviewService(database.CreateFactory(), currentUser);
    }

    private static async Task<Supplier> AddSupplierAsync(AppDbContext db)
    {
        var supplier = new Supplier
        {
            Name = "Preferred Supplier",
            ContactPerson = "Supplier Contact",
            ContactNumber = "555-0400",
            Email = "supplier@example.com",
            Address = "3 Supplier Street",
            Status = SupplierStatus.Active
        };

        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        return supplier;
    }

    private static async Task<PartEntity> AddPartAsync(
        AppDbContext db,
        int? supplierId,
        int stockOnHand,
        int reorderLevel,
        int branchId)
    {
        var token = Guid.NewGuid().ToString("N");
        var part = new PartEntity
        {
            PartNo = $"PART-{token[..8]}",
            Category = new PartCategory { Name = $"Category {token}", Description = "Test" },
            Name = "Test part",
            Description = "Test part",
            Brand = "Test brand",
            Unit = "pc",
            CostPrice = 100m,
            SellingPrice = 110m,
            SupplierId = supplierId
        };

        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.Add(new PartStock
        {
            PartId = part.Id,
            BranchId = branchId,
            QuantityOnHand = stockOnHand,
            ReorderLevel = reorderLevel
        });
        await db.SaveChangesAsync();

        return part;
    }
}
