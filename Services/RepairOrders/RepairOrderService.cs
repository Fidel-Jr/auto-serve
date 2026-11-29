using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Technician;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.RepairOrders;

public sealed record TechnicianAssignmentOption(
    int Id,
    string TechnicianNo,
    string FullName,
    string Specialization,
    int OpenJobs);

public sealed record CheckInRepairOrderContext(
    Customer Customer,
    Vehicle Vehicle,
    Branch Branch,
    int LastMileage,
    IReadOnlyList<TechnicianAssignmentOption> Technicians);

public sealed record CreateRepairOrderRequest(
    int CustomerId,
    int VehicleId,
    string Complaint,
    string RequestedService,
    int MileageIn,
    int? TechnicianId);

public sealed record RepairOrderJobCard(
    RepairOrder RepairOrder,
    string BranchName,
    string BranchCode,
    string CustomerName,
    string CustomerNo,
    string CustomerContact,
    string VehicleNo,
    string PlateNumber,
    string VehicleDescription,
    int ModelYear,
    string VehicleColor,
    string ChassisNumber,
    string TechnicianName,
    string TechnicianNo,
    string CreatedByName,
    string StatusText);

public interface IRepairOrderService
{
    Task<CheckInRepairOrderContext?> GetCheckInContextAsync(
        int customerId,
        int vehicleId,
        CancellationToken cancellationToken = default);

    Task<RepairOrder> CreateAsync(
        CreateRepairOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<RepairOrderJobCard?> GetJobCardAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);
}

public sealed class RepairOrderService : IRepairOrderService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;

    public RepairOrderService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
    }

    public async Task<CheckInRepairOrderContext?> GetCheckInContextAsync(
        int customerId,
        int vehicleId,
        CancellationToken cancellationToken = default)
    {
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var customer = await dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);

        var vehicle = await dbContext.Vehicles
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == branchId, cancellationToken);

        if (customer is null || vehicle is null || branch is null ||
            vehicle.CustomerId != customer.Id)
        {
            return null;
        }

        var technicians = await GetAvailableTechniciansAsync(dbContext, branchId, cancellationToken);

        return new CheckInRepairOrderContext(
            customer,
            vehicle,
            branch,
            vehicle.CurrentMileage,
            technicians);
    }

    public async Task<RepairOrder> CreateAsync(
        CreateRepairOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        _currentUser.EnsurePermission(Permissions.CheckInCreate);

        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("The current user could not be identified.");

        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        var complaint = request.Complaint?.Trim() ?? string.Empty;
        var requestedService = request.RequestedService?.Trim() ?? string.Empty;

        if (complaint.Length == 0)
        {
            throw new InvalidOperationException("Enter the customer's complaint.");
        }

        if (complaint.Length > 500)
        {
            throw new InvalidOperationException("The complaint must be 500 characters or fewer.");
        }

        if (requestedService.Length > 255)
        {
            throw new InvalidOperationException("The requested service must be 255 characters or fewer.");
        }

        if (request.MileageIn <= 0)
        {
            throw new InvalidOperationException("Enter the mileage in kilometers.");
        }

        if (request.TechnicianId is null or <= 0)
        {
            throw new InvalidOperationException("Assign an available technician.");
        }

        return await _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(
                request,
                complaint,
                requestedService,
                branchId,
                userId,
                cancellationToken),
            cancellationToken);
    }

    private async Task<RepairOrder> CreateOnceAsync(
        CreateRepairOrderRequest request,
        string complaint,
        string requestedService,
        int branchId,
        int userId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var customer = await dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken)
            ?? throw new InvalidOperationException("The customer no longer exists.");

        if (customer.Status != CustomerStatus.Active)
        {
            throw new InvalidOperationException("This customer is inactive and cannot be checked in.");
        }

        var vehicle = await dbContext.Vehicles
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == request.VehicleId, cancellationToken)
            ?? throw new InvalidOperationException("The vehicle no longer exists.");

        if (vehicle.CustomerId != customer.Id)
        {
            throw new InvalidOperationException("The selected vehicle does not belong to this customer.");
        }

        if (vehicle.Status != VehicleStatus.Active)
        {
            throw new InvalidOperationException("This vehicle is inactive and cannot be checked in.");
        }

        var technician = await dbContext.Technicians
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TechnicianId, cancellationToken)
            ?? throw new InvalidOperationException("The selected technician no longer exists.");

        if (technician.BranchId != branchId)
        {
            throw new InvalidOperationException(
                "Only technicians from your branch can be assigned to this repair order.");
        }

        if (technician.Status != TechnicianStatus.Active)
        {
            throw new InvalidOperationException("The selected technician is not available.");
        }

        var now = DateTime.UtcNow;

        var repairOrder = new RepairOrder
        {
            BranchId = branchId,
            RoNumber = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.RepairOrder, branchId, cancellationToken),
            CustomerId = customer.Id,
            VehicleId = vehicle.Id,
            TechnicianId = technician.Id,
            CreatedBy = userId,
            Complaint = complaint,
            RequestedService = requestedService,
            MileageIn = request.MileageIn,
            Status = (int)RepairOrderStatus.PendingInspection,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.RepairOrders.Add(repairOrder);

        dbContext.RepairOrderStatusHistory.Add(new RepairOrderStatusHistory
        {
            RepairOrder = repairOrder,
            FromStatus = null,
            ToStatus = (int)RepairOrderStatus.PendingInspection,
            ChangedBy = userId,
            Remarks = "Repair order created at check-in.",
            CreatedAt = now
        });

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Created",
            TableName = "RepairOrders",
            RecordId = repairOrder.Id,
            RecordLabel = repairOrder.RoNumber,
            Description = "Repair order created at check-in.",
            NewValues = $"{{\"Status\":{(int)RepairOrderStatus.PendingInspection}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return repairOrder;
    }

    public async Task<RepairOrderJobCard?> GetJobCardAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .AsNoTracking()
            .Include(r => r.Branch)
            .Include(r => r.Customer)
            .Include(r => r.Vehicle)
            .Include(r => r.Technician)
            .Include(r => r.CreatedByUser)
            .FirstOrDefaultAsync(r => r.Id == repairOrderId, cancellationToken);

        if (repairOrder is null || repairOrder.Customer is null || repairOrder.Vehicle is null)
        {
            return null;
        }

        var vehicle = repairOrder.Vehicle;

        return new RepairOrderJobCard(
            repairOrder,
            repairOrder.Branch?.Name ?? "—",
            repairOrder.Branch?.BranchCode ?? "—",
            repairOrder.Customer.Name,
            repairOrder.Customer.CustomerNo,
            repairOrder.Customer.ContactNumber,
            vehicle.VehicleNo,
            vehicle.PlateNumber,
            string.Join(" ", new[] { vehicle.Make, vehicle.Model }
                .Where(part => !string.IsNullOrWhiteSpace(part))),
            vehicle.ModelYear,
            vehicle.Color ?? string.Empty,
            vehicle.ChassisNumber ?? string.Empty,
            repairOrder.Technician is null
                ? "Unassigned"
                : $"{repairOrder.Technician.FirstName} {repairOrder.Technician.LastName}".Trim(),
            repairOrder.Technician?.TechnicianNo ?? "—",
            repairOrder.CreatedByUser?.FullName ?? "—",
            repairOrder.Status.ToDisplayText());
    }

    private static async Task<IReadOnlyList<TechnicianAssignmentOption>> GetAvailableTechniciansAsync(
        AppDbContext dbContext,
        int branchId,
        CancellationToken cancellationToken)
    {
        var technicians = await dbContext.Technicians
            .AsNoTracking()
            .Where(t => t.BranchId == branchId && t.Status == TechnicianStatus.Active)
            .OrderBy(t => t.TechnicianNo)
            .ToListAsync(cancellationToken);

        if (technicians.Count == 0)
        {
            return Array.Empty<TechnicianAssignmentOption>();
        }

        var technicianIds = technicians.Select(t => t.Id).ToList();

        var openJobs = await dbContext.RepairOrders
            .AsNoTracking()
            .Where(r => r.TechnicianId != null &&
                        technicianIds.Contains(r.TechnicianId.Value) &&
                        r.Status != (int)RepairOrderStatus.Completed &&
                        r.Status != (int)RepairOrderStatus.Cancelled)
            .GroupBy(r => r.TechnicianId!.Value)
            .Select(group => new { TechnicianId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.TechnicianId, row => row.Count, cancellationToken);

        return technicians
            .Select(technician => new TechnicianAssignmentOption(
                technician.Id,
                technician.TechnicianNo,
                $"{technician.FirstName} {technician.LastName}".Trim(),
                technician.Specialization,
                openJobs.TryGetValue(technician.Id, out var count) ? count : 0))
            .ToList();
    }
}
