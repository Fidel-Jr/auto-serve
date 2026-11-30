using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Service;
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

public sealed record RepairOrderListRow(
    int Id,
    string RoNumber,
    string CustomerName,
    string VehicleSummary,
    int Status,
    string StatusText,
    DateTime CreatedAt);

public sealed record JobCardServiceOption(Service Service);

public sealed record JobCardPartOption(
    Part Part,
    int QuantityOnHand,
    int ReorderLevel);

public sealed record JobCardEncodingContext(
    RepairOrderJobCard JobCard,
    Diagnosis? Diagnosis,
    Estimate? Estimate,
    IReadOnlyList<JobCardServiceOption> Services,
    IReadOnlyList<JobCardPartOption> Parts,
    IReadOnlyList<RepairOrderLabor> LaborLines,
    IReadOnlyList<RepairOrderPart> PartLines);

public sealed record JobCardLaborInput(
    int? ServiceId,
    string Description,
    bool IsCustom,
    decimal EstimatedHours);

public sealed record JobCardPartInput(
    int? PartId,
    string Description,
    bool IsSpecialOrder,
    int Quantity);

public sealed record EncodeJobCardRequest(
    int RepairOrderId,
    string Findings,
    string? Notes,
    DateTime? DiagnosedAt,
    IReadOnlyList<JobCardLaborInput> LaborLines,
    IReadOnlyList<JobCardPartInput> PartLines);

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

    Task<IReadOnlyList<RepairOrderListRow>> GetListAsync(
        CancellationToken cancellationToken = default);

    Task<JobCardEncodingContext?> GetJobCardEncodingAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);

    Task EncodeJobCardAsync(
        EncodeJobCardRequest request,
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

    public async Task<IReadOnlyList<RepairOrderListRow>> GetListAsync(
        CancellationToken cancellationToken = default)
    {
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var repairOrders = await dbContext.RepairOrders
            .AsNoTracking()
            .Where(order => order.BranchId == branchId)
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .OrderByDescending(order => order.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return repairOrders.Select(order => new RepairOrderListRow(
            order.Id,
            order.RoNumber,
            order.Customer?.Name ?? "Unknown customer",
            order.Vehicle is null
                ? "Unknown vehicle"
                : string.Join(" ", new[] { order.Vehicle.PlateNumber, order.Vehicle.Make, order.Vehicle.Model }
                    .Where(value => !string.IsNullOrWhiteSpace(value))),
            order.Status,
            order.Status.ToDisplayText(),
            order.CreatedAt)).ToList();
    }

    public async Task<JobCardEncodingContext?> GetJobCardEncodingAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .AsNoTracking()
            .Include(r => r.Branch)
            .Include(r => r.Customer)
            .Include(r => r.Vehicle)
            .Include(r => r.Technician)
            .Include(r => r.CreatedByUser)
            .FirstOrDefaultAsync(r => r.Id == repairOrderId && r.BranchId == branchId, cancellationToken);

        if (repairOrder is null || repairOrder.Customer is null || repairOrder.Vehicle is null)
        {
            return null;
        }

        var jobCard = await GetJobCardAsync(repairOrderId, cancellationToken);
        if (jobCard is null)
        {
            return null;
        }

        var diagnosis = await dbContext.Diagnoses
            .AsNoTracking()
            .Where(d => d.RepairOrderId == repairOrderId)
            .OrderByDescending(d => d.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var estimate = await dbContext.Estimates
            .AsNoTracking()
            .Where(e => e.RepairOrderId == repairOrderId)
            .OrderByDescending(e => e.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);

        IReadOnlyList<RepairOrderLabor> existingLaborLines = estimate is null
            ? Array.Empty<RepairOrderLabor>()
            : await dbContext.RepairOrderLabor
                .AsNoTracking()
                .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
                .OrderBy(line => line.Id)
                .ToListAsync(cancellationToken);

        IReadOnlyList<RepairOrderPart> existingPartLines = estimate is null
            ? Array.Empty<RepairOrderPart>()
            : await dbContext.RepairOrderParts
                .AsNoTracking()
                .Where(line => line.EstimateId == estimate.Id && !line.IsDeleted)
                .OrderBy(line => line.Id)
                .ToListAsync(cancellationToken);

        var services = await dbContext.Services
            .AsNoTracking()
            .Where(s => s.Status == ServiceStatus.Active)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);

        var parts = await dbContext.Parts
            .AsNoTracking()
            .Where(p => p.Status == PartStatus.Active)
            .Include(p => p.Stocks.Where(stock => stock.BranchId == branchId))
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

        return new JobCardEncodingContext(
            jobCard,
            diagnosis,
            estimate,
            services.Select(service => new JobCardServiceOption(service)).ToList(),
            parts.Select(part =>
            {
                var stock = part.Stocks.FirstOrDefault();
                return new JobCardPartOption(
                    part,
                    stock?.QuantityOnHand ?? 0,
                    stock?.ReorderLevel ?? 0);
            }).ToList(),
            existingLaborLines,
            existingPartLines);
    }

    public async Task EncodeJobCardAsync(
        EncodeJobCardRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.RepairOrdersRecordWork);

        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("The current user could not be identified.");
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");
        var findings = request.Findings?.Trim() ?? string.Empty;
        var notes = request.Notes?.Trim();

        if (findings.Length == 0 || findings.Length > 1000)
        {
            throw new InvalidOperationException("Enter findings up to 1,000 characters.");
        }

        if (notes?.Length > 500)
        {
            throw new InvalidOperationException("Notes must be 500 characters or fewer.");
        }

        var laborLines = request.LaborLines ?? Array.Empty<JobCardLaborInput>();
        var partLines = request.PartLines ?? Array.Empty<JobCardPartInput>();

        if (laborLines.Count == 0 && partLines.Count == 0)
        {
            throw new InvalidOperationException("Add at least one service or part line.");
        }

        if (laborLines.Any(line => line.EstimatedHours <= 0 || line.EstimatedHours > 999.99m))
        {
            throw new InvalidOperationException("Estimated hours must be greater than zero and no more than 999.99.");
        }

        if (partLines.Any(line => line.Quantity <= 0))
        {
            throw new InvalidOperationException("Part quantities must be greater than zero.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .FirstOrDefaultAsync(r => r.Id == request.RepairOrderId && r.BranchId == branchId, cancellationToken)
            ?? throw new InvalidOperationException("The repair order was not found in your branch.");

        if ((RepairOrderStatus)repairOrder.Status is not (RepairOrderStatus.PendingInspection or RepairOrderStatus.Diagnosing))
        {
            throw new InvalidOperationException("This repair order is no longer being diagnosed.");
        }

        if (repairOrder.TechnicianId is null)
        {
            throw new InvalidOperationException("Assign a technician before encoding the diagnosis.");
        }

        var serviceIds = laborLines.Where(line => !line.IsCustom).Select(line => line.ServiceId).ToList();
        if (serviceIds.Any(id => id is null or <= 0) || serviceIds.Distinct().Count() != serviceIds.Count)
        {
            throw new InvalidOperationException("Select a catalog service for each non-custom service line.");
        }

        var services = await dbContext.Services
            .Where(service => serviceIds.Contains(service.Id) && service.Status == ServiceStatus.Active)
            .ToDictionaryAsync(service => service.Id, cancellationToken);

        if (services.Count != serviceIds.Count)
        {
            throw new InvalidOperationException("One or more selected services are no longer active.");
        }

        var partIds = partLines.Where(line => !line.IsSpecialOrder).Select(line => line.PartId).ToList();
        if (partIds.Any(id => id is null or <= 0) || partIds.Distinct().Count() != partIds.Count)
        {
            throw new InvalidOperationException("Select a catalog part for each non-special-order line.");
        }

        var parts = await dbContext.Parts
            .Where(part => partIds.Contains(part.Id) && part.Status == PartStatus.Active)
            .ToDictionaryAsync(part => part.Id, cancellationToken);

        if (parts.Count != partIds.Count)
        {
            throw new InvalidOperationException("One or more selected parts are no longer active.");
        }

        var now = DateTime.UtcNow;
        var estimate = await dbContext.Estimates
            .Where(e => e.RepairOrderId == repairOrder.Id)
            .OrderByDescending(e => e.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);

        if (estimate is null)
        {
            estimate = new Estimate
            {
                EstimateNo = await _documentNumbers.NextAsync(
                    dbContext, DocumentTypes.Estimate, branchId, cancellationToken),
                RepairOrderId = repairOrder.Id,
                VersionNo = 1,
                PreparedBy = userId,
                Status = 1,
                VatRate = 0,
                CreatedAt = now,
                UpdatedAt = now
            };
            dbContext.Estimates.Add(estimate);
        }
        else
        {
            estimate.PreparedBy = userId;
            estimate.UpdatedAt = now;
            foreach (var oldLine in await dbContext.RepairOrderLabor
                .Where(line => line.EstimateId == estimate.Id)
                .ToListAsync(cancellationToken))
            {
                oldLine.IsDeleted = true;
                oldLine.UpdatedAt = now;
            }
            foreach (var oldLine in await dbContext.RepairOrderParts
                .Where(line => line.EstimateId == estimate.Id)
                .ToListAsync(cancellationToken))
            {
                oldLine.IsDeleted = true;
                oldLine.UpdatedAt = now;
            }
        }

        var diagnosis = await dbContext.Diagnoses
            .Where(d => d.RepairOrderId == repairOrder.Id)
            .OrderByDescending(d => d.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (diagnosis is null)
        {
            diagnosis = new Diagnosis
            {
                RepairOrderId = repairOrder.Id,
                TechnicianId = repairOrder.TechnicianId.Value,
                EncodedBy = userId,
                CreatedAt = now
            };
            dbContext.Diagnoses.Add(diagnosis);
        }

        diagnosis.TechnicianId = repairOrder.TechnicianId.Value;
        diagnosis.EncodedBy = userId;
        diagnosis.Findings = findings;
        diagnosis.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes;
        diagnosis.DiagnosedAt = request.DiagnosedAt ?? now;
        diagnosis.SubmittedAt = now;
        diagnosis.UpdatedAt = now;

        foreach (var line in laborLines)
        {
            var description = line.IsCustom
                ? line.Description?.Trim() ?? string.Empty
                : services[line.ServiceId!.Value].Name;
            if (description.Length == 0 || description.Length > 255)
            {
                throw new InvalidOperationException("Each service line needs a description up to 255 characters.");
            }

            dbContext.RepairOrderLabor.Add(new RepairOrderLabor
            {
                RepairOrderId = repairOrder.Id,
                Estimate = estimate,
                ServiceId = line.IsCustom ? null : line.ServiceId,
                Description = description,
                IsCustom = line.IsCustom,
                TechnicianId = repairOrder.TechnicianId,
                EstimatedHours = line.EstimatedHours,
                Status = 1,
                EncodedBy = userId,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        foreach (var line in partLines)
        {
            var description = line.IsSpecialOrder
                ? line.Description?.Trim() ?? string.Empty
                : parts[line.PartId!.Value].Name;
            if (description.Length == 0 || description.Length > 255)
            {
                throw new InvalidOperationException("Each part line needs a description up to 255 characters.");
            }

            dbContext.RepairOrderParts.Add(new RepairOrderPart
            {
                RepairOrderId = repairOrder.Id,
                Estimate = estimate,
                PartId = line.IsSpecialOrder ? null : line.PartId,
                Description = description,
                IsSpecialOrder = line.IsSpecialOrder,
                Quantity = line.Quantity,
                Status = 1,
                EncodedBy = userId,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        estimate.UpdatedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
