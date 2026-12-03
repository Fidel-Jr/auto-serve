using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.EntityFrameworkCore;
using BranchEntity = AutoServe.Entities.Branch.Branch;

namespace AutoServe.Tests.Testing;

internal sealed record SeedData(
    BranchEntity Branch,
    Role Role,
    User User,
    Customer Customer,
    Vehicle Vehicle,
    RepairOrder RepairOrder);

internal sealed record EstimateSeed(
    Estimate Estimate,
    IReadOnlyList<RepairOrderLabor> LaborLines,
    IReadOnlyList<RepairOrderPart> PartLines);

internal static class Seed
{
    private static int _next;

    private static int Next() => Interlocked.Increment(ref _next);

    public static async Task<SeedData> CreateCoreAsync(
        AppDbContext db,
        CustomerType customerType = CustomerType.Individual,
        RepairOrderStatus repairOrderStatus = RepairOrderStatus.EstimateSent,
        string branchCode = "MAIN")
    {
        var number = Next();

        var branch = new BranchEntity
        {
            BranchCode = branchCode,
            Name = $"Branch {number}",
            Address = "1 Test Street",
            ContactNumber = "555-0100",
            Status = BranchStatus.Active
        };
        db.Branches.Add(branch);

        var role = new Role
        {
            Name = $"Role {number}",
            Description = "Test role",
            IsSystem = true
        };
        db.Roles.Add(role);

        var user = new User
        {
            Branch = branch,
            Role = role,
            Username = $"user{number}",
            PasswordHash = "test-hash",
            FullName = "Test User",
            CreatedBy = 1,
            Status = UserStatus.Active
        };
        db.Users.Add(user);

        var customer = new Customer
        {
            CustomerNo = $"CUST{number}",
            CustomerType = customerType,
            Name = customerType == CustomerType.Company ? "Test Company" : "Test Customer",
            ContactNumber = "555-0200",
            Email = "test@example.com",
            Address = "2 Test Street",
            Note = "Test customer",
            Status = CustomerStatus.Active
        };
        db.Customers.Add(customer);

        var vehicle = new Vehicle
        {
            VehicleNo = $"VEH{number}",
            Customer = customer,
            PlateNumber = $"PL{number:D5}",
            Make = "Toyota",
            Model = "Corolla",
            ModelYear = 2024,
            VehicleType = VehicleType.Car,
            Color = "Blue",
            ChassisNumber = $"CHASSIS{number}",
            CurrentMileage = 12000,
            AssignedDriver = "Test Driver",
            Status = VehicleStatus.Active
        };
        db.Vehicles.Add(vehicle);

        var repairOrder = new RepairOrder
        {
            Branch = branch,
            RoNumber = $"RO-{number:D5}",
            Customer = customer,
            Vehicle = vehicle,
            CreatedByUser = user,
            Complaint = "Test complaint",
            RequestedService = "Test service",
            MileageIn = 12000,
            Status = (int)repairOrderStatus
        };
        db.RepairOrders.Add(repairOrder);

        await db.SaveChangesAsync();
        return new SeedData(branch, role, user, customer, vehicle, repairOrder);
    }

    public static async Task<EstimateSeed> AddEstimateAsync(
        AppDbContext db,
        SeedData seed,
        EstimateStatus status,
        int versionNo = 1,
        string? estimateNo = null,
        decimal laborSubtotal = 0m,
        decimal partsSubtotal = 0m,
        decimal discount = 0m,
        decimal vatRate = 0m,
        decimal vatAmount = 0m,
        decimal total = 0m,
        string? notes = null)
    {
        var estimate = new Estimate
        {
            EstimateNo = estimateNo ?? $"EST-{Next():D5}",
            RepairOrderId = seed.RepairOrder.Id,
            VersionNo = versionNo,
            PreparedBy = seed.User.Id,
            Status = (int)status,
            PartsSubtotal = partsSubtotal,
            LaborSubtotal = laborSubtotal,
            DiscountAmount = discount,
            VatRate = vatRate,
            VatAmount = vatAmount,
            TotalAmount = total,
            SentAt = status == EstimateStatus.Draft ? null : DateTime.UtcNow,
            Notes = notes
        };
        db.Estimates.Add(estimate);
        await db.SaveChangesAsync();

        return new EstimateSeed(estimate, Array.Empty<RepairOrderLabor>(), Array.Empty<RepairOrderPart>());
    }

    public static async Task<RepairOrderLabor> AddLaborLineAsync(
        AppDbContext db,
        SeedData seed,
        Estimate estimate,
        decimal hours = 1m,
        decimal? laborRate = null,
        decimal? lineTotal = null,
        bool isCustom = true,
        int? serviceId = null,
        int status = (int)RepairOrderLineStatus.Pending,
        string description = "Test labor")
    {
        var line = new RepairOrderLabor
        {
            RepairOrderId = seed.RepairOrder.Id,
            EstimateId = estimate.Id,
            ServiceId = serviceId,
            Description = description,
            IsCustom = isCustom,
            EstimatedHours = hours,
            LaborRate = laborRate,
            LineTotal = lineTotal,
            Status = status,
            EncodedBy = seed.User.Id
        };
        db.RepairOrderLabor.Add(line);
        await db.SaveChangesAsync();
        return line;
    }

    public static async Task<RepairOrderPart> AddPartLineAsync(
        AppDbContext db,
        SeedData seed,
        Estimate estimate,
        int quantity = 1,
        decimal? unitPrice = null,
        decimal? lineTotal = null,
        bool isSpecialOrder = true,
        int? partId = null,
        int status = (int)RepairOrderLineStatus.Pending,
        string description = "Test part")
    {
        var line = new RepairOrderPart
        {
            RepairOrderId = seed.RepairOrder.Id,
            EstimateId = estimate.Id,
            PartId = partId,
            Description = description,
            IsSpecialOrder = isSpecialOrder,
            Quantity = quantity,
            UnitPrice = unitPrice,
            LineTotal = lineTotal,
            Status = status,
            EncodedBy = seed.User.Id
        };
        db.RepairOrderParts.Add(line);
        await db.SaveChangesAsync();
        return line;
    }

    public static async Task<CustomerContacts> AddContactAsync(
        AppDbContext db,
        SeedData seed,
        string fullName = "Approver",
        bool canApproveRepairs = true,
        bool isPrimary = false,
        bool isDeleted = false)
    {
        var contact = new CustomerContacts
        {
            CustomerId = seed.Customer.Id,
            FullName = fullName,
            Position = "Fleet Manager",
            ContactNumber = "555-0300",
            Email = "approver@example.com",
            CanApproveRepairs = canApproveRepairs,
            IsPrimary = isPrimary,
            IsDeleted = isDeleted
        };
        db.CustomerContacts.Add(contact);
        await db.SaveChangesAsync();
        return contact;
    }

    public static RepairOrderJobCard CreateJobCard(SeedData seed) =>
        new(
            seed.RepairOrder,
            seed.Branch.Name,
            seed.Branch.BranchCode,
            seed.Customer.Name,
            seed.Customer.CustomerNo,
            "Primary Contact",
            seed.Vehicle.VehicleNo,
            seed.Vehicle.PlateNumber,
            $"{seed.Vehicle.Make} {seed.Vehicle.Model}",
            seed.Vehicle.ModelYear,
            seed.Vehicle.Color,
            seed.Vehicle.ChassisNumber,
            "Test Technician",
            "TECH-0001",
            seed.User.FullName,
            seed.RepairOrder.Status.ToDisplayText());

    public static EstimateService CreateEstimateService(
        SqliteTestDatabase database,
        FakeCurrentUser currentUser,
        FakeDocumentNumberService? documentNumbers = null,
        FakeRepairOrderService? repairOrders = null,
        FakeStatusWorkflowService? statusWorkflow = null) =>
        new(
            database.CreateFactory(),
            documentNumbers ?? new FakeDocumentNumberService(),
            repairOrders ?? new FakeRepairOrderService(),
            statusWorkflow ?? new FakeStatusWorkflowService(),
            currentUser);

    public static FakeCurrentUser CurrentUser(SeedData seed, string? roleName = RoleNames.ServiceAdvisor) =>
        new()
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = roleName
        };
}
