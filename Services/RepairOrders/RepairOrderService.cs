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
using AutoServe.Services.Parts;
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

public sealed record UpdateRepairOrderRequest(
    int RepairOrderId,
    string Complaint,
    string RequestedService,
    int MileageIn,
    int? TechnicianId);

public sealed record CancelRepairOrderRequest(
    int RepairOrderId,
    string Reason);

public sealed record MarkAwaitingPartsRequest(
    int RepairOrderId,
    IReadOnlyList<int> MissingPartLineIds);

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

public sealed record RepairOrderListFilter(
    string? Search,
    int? Status,
    int? TechnicianId,
    int Page,
    int PageSize,
    int? BranchId = null);

public sealed record RepairOrderListStats(
    int Open,
    int WaitingForJobCard,
    int NeedsEstimate,
    int WaitingForCustomer);

public sealed record RepairOrderTechnicianOption(int Id, string FullName);

public sealed record RepairOrderBranchOption(int Id, string Name, string BranchCode);

public sealed record RepairOrderListContext(
    string BranchName,
    string BranchCode,
    RepairOrderListStats Stats,
    IReadOnlyDictionary<int, int> StatusCounts,
    int TotalCount,
    IReadOnlyList<RepairOrderTechnicianOption> Technicians,
    bool CanSelectBranch = false,
    IReadOnlyList<RepairOrderBranchOption>? Branches = null);

public sealed record RepairOrderListRow(
    int Id,
    string RoNumber,
    string CustomerName,
    CustomerType CustomerType,
    string VehiclePlate,
    string VehicleMake,
    string VehicleModel,
    int VehicleModelYear,
    string TechnicianName,
    string TechnicianNo,
    int Status,
    string StatusText,
    decimal? EstimateTotal,
    DateTime UpdatedAt,
    string BranchName = "",
    string BranchCode = "");

public sealed record RepairOrderPage(
    IReadOnlyList<RepairOrderListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record JobCardServiceOption(Service Service);

public sealed record JobCardPartOption(
    Part Part,
    int QuantityOnHand,
    int ReorderLevel);

public sealed record JobCardStatusHistoryRow(
    int Status,
    string StatusText,
    string ChangedByName,
    DateTime CreatedAt,
    string? Remarks);

public sealed record JobCardEncodingContext(
    RepairOrderJobCard JobCard,
    Diagnosis? Diagnosis,
    Estimate? Estimate,
    IReadOnlyList<JobCardServiceOption> Services,
    IReadOnlyList<JobCardPartOption> Parts,
    IReadOnlyList<RepairOrderLabor> LaborLines,
    IReadOnlyList<RepairOrderPart> PartLines,
    IReadOnlyList<JobCardStatusHistoryRow> StatusHistory);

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

public sealed record RepairOrderCompletionLaborRow(
    int Id,
    string Description,
    string CategoryName,
    decimal EstimatedHours,
    decimal? ActualHours);

public sealed record RepairOrderCompletionPartRow(
    int Id,
    string Description,
    string PartNo,
    string Meta,
    bool IsCatalogPart,
    int QuantityApproved,
    int QuantityIssued,
    int QuantityUsed)
{
    public int QuantityReturned => Math.Max(0, QuantityIssued - QuantityUsed);
}

public sealed record RepairOrderCompletionContext(
    int RepairOrderId,
    string RoNumber,
    int Status,
    string StatusText,
    string BranchName,
    string BranchCode,
    string CustomerName,
    string CustomerNo,
    bool IsCompany,
    string VehiclePlate,
    string VehicleDescription,
    int VehicleModelYear,
    string TechnicianName,
    string TechnicianNo,
    DateTime? JobCardReturnedAt,
    string? CompletionNote,
    DateTime? CompletedAt,
    string? CompletedByName,
    IReadOnlyList<RepairOrderCompletionLaborRow> LaborLines,
    IReadOnlyList<RepairOrderCompletionPartRow> PartLines)
{
    public bool AllPartsIssued =>
        PartLines.All(line => line.QuantityIssued >= line.QuantityApproved);
}

public sealed record CompleteRepairOrderLaborInput(
    int RepairOrderLaborId,
    decimal ActualHours);

public sealed record CompleteRepairOrderPartInput(
    int RepairOrderPartId,
    int QuantityUsed);

public sealed record CompleteRepairOrderRequest(
    int RepairOrderId,
    IReadOnlyList<CompleteRepairOrderLaborInput> LaborLines,
    IReadOnlyList<CompleteRepairOrderPartInput> PartLines,
    string? CompletionNote);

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

    Task<RepairOrderListContext> GetListContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default);

    Task<RepairOrderPage> GetPageAsync(
        RepairOrderListFilter filter,
        CancellationToken cancellationToken = default);

    Task<JobCardEncodingContext?> GetJobCardEncodingAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);

    Task EncodeJobCardAsync(
        EncodeJobCardRequest request,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(
        UpdateRepairOrderRequest request,
        CancellationToken cancellationToken = default);

    Task CancelAsync(
        CancelRepairOrderRequest request,
        CancellationToken cancellationToken = default);

    Task StartWorkAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);

    Task MarkAwaitingPartsAsync(
        MarkAwaitingPartsRequest request,
        CancellationToken cancellationToken = default);

    Task<RepairOrderCompletionContext?> GetCompletionContextAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(
        CompleteRepairOrderRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class RepairOrderService : IRepairOrderService
{
    private static readonly string[] CompletionRoles =
    {
        RoleNames.ServiceAdvisor,
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;
    private readonly IStatusWorkflowService _statusWorkflow;
    private readonly IStockService _stockService;

    public RepairOrderService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser,
        IStatusWorkflowService statusWorkflow,
        IStockService stockService)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
        _statusWorkflow = statusWorkflow;
        _stockService = stockService;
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
            .Include(r => r.CompletedByUser)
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

    public async Task<RepairOrderListContext> GetListContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default)
    {
        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canSelectBranch
            ? (branchId is > 0 ? branchId : null)
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var ordersQuery = dbContext.RepairOrders.AsNoTracking().AsQueryable();
        if (scopedBranchId is int filterBranchId)
        {
            ordersQuery = ordersQuery.Where(order => order.BranchId == filterBranchId);
        }

        var statusCounts = await ordersQuery
            .GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, cancellationToken);

        var totalCount = statusCounts.Values.Sum();
        if (statusCounts.TryGetValue((int)RepairOrderStatus.Invoiced, out var invoicedCount) && invoicedCount > 0)
        {
            statusCounts[(int)RepairOrderStatus.Completed] =
                (statusCounts.TryGetValue((int)RepairOrderStatus.Completed, out var completedCount) ? completedCount : 0) + invoicedCount;
        }

        var branches = canSelectBranch
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(item => !item.IsDeleted)
                .OrderBy(item => item.Name)
                .Select(item => new RepairOrderBranchOption(item.Id, item.Name, item.BranchCode))
                .ToListAsync(cancellationToken)
            : Array.Empty<RepairOrderBranchOption>().ToList();

        var selectedBranch = scopedBranchId is int id
            ? await dbContext.Branches
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == id, cancellationToken)
            : null;

        var techniciansQuery = dbContext.Technicians
            .AsNoTracking()
            .Where(technician => technician.Status == TechnicianStatus.Active);
        if (scopedBranchId is int techBranchId)
        {
            techniciansQuery = techniciansQuery.Where(technician => technician.BranchId == techBranchId);
        }

        var technicians = await techniciansQuery
            .OrderBy(technician => technician.FirstName)
            .ThenBy(technician => technician.LastName)
            .Select(technician => new { technician.Id, technician.FirstName, technician.LastName })
            .ToListAsync(cancellationToken);

        int CountOf(int status) => statusCounts.TryGetValue(status, out var count) ? count : 0;

        var open = statusCounts
            .Where(pair => ((RepairOrderStatus)pair.Key).IsOpen())
            .Sum(pair => pair.Value);

        var stats = new RepairOrderListStats(
            open,
            CountOf((int)RepairOrderStatus.PendingInspection),
            CountOf((int)RepairOrderStatus.AwaitingEstimate),
            CountOf((int)RepairOrderStatus.EstimateSent));

        return new RepairOrderListContext(
            selectedBranch?.Name ?? (canSelectBranch ? "All branches" : "—"),
            selectedBranch?.BranchCode ?? (canSelectBranch ? "ALL" : "—"),
            stats,
            statusCounts,
            totalCount,
            technicians
                .Select(technician => new RepairOrderTechnicianOption(
                    technician.Id,
                    $"{technician.FirstName} {technician.LastName}".Trim()))
                .ToList(),
            canSelectBranch,
            branches);
    }

    public async Task<RepairOrderPage> GetPageAsync(
        RepairOrderListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var canSelectBranch = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canSelectBranch
            ? (filter.BranchId is > 0 ? filter.BranchId : null)
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.RepairOrders
            .AsNoTracking()
            .Include(order => order.Branch)
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .Include(order => order.Technician)
            .AsQueryable();

        if (scopedBranchId is int branchId)
        {
            query = query.Where(order => order.BranchId == branchId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(order =>
                EF.Functions.Like(order.RoNumber, pattern) ||
                EF.Functions.Like(order.Customer!.Name, pattern) ||
                EF.Functions.Like(order.Vehicle!.PlateNumber, pattern) ||
                EF.Functions.Like(order.Vehicle!.Make, pattern) ||
                EF.Functions.Like(order.Vehicle!.Model, pattern));
        }

        if (filter.Status is not null)
        {
            query = filter.Status == (int)RepairOrderStatus.Completed
                ? query.Where(order => order.Status == (int)RepairOrderStatus.Completed || order.Status == (int)RepairOrderStatus.Invoiced)
                : query.Where(order => order.Status == filter.Status);
        }

        if (filter.TechnicianId is not null)
        {
            query = query.Where(order => order.TechnicianId == filter.TechnicianId);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var orders = await query
            .OrderByDescending(order => order.UpdatedAt)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var orderIds = orders.Select(order => order.Id).ToList();

        var latestTotals = orderIds.Count == 0
            ? new Dictionary<int, decimal>()
            : (await dbContext.Estimates
                .AsNoTracking()
                .Where(estimate => orderIds.Contains(estimate.RepairOrderId))
                .Select(estimate => new { estimate.RepairOrderId, estimate.VersionNo, estimate.TotalAmount })
                .ToListAsync(cancellationToken))
                .GroupBy(estimate => estimate.RepairOrderId)
                .ToDictionary(
                    group => group.Key,
                    group => group.OrderByDescending(estimate => estimate.VersionNo).First().TotalAmount);

        var canViewCosts = _currentUser.HasPermission(Permissions.RepairOrdersViewCosts)
            || _currentUser.HasPermission(Permissions.EstimatesViewCosts);

        var rows = orders.Select(order =>
        {
            var technicianName = order.Technician is null
                ? "Unassigned"
                : $"{order.Technician.FirstName} {order.Technician.LastName}".Trim();

            decimal? estimateTotal = canViewCosts && latestTotals.TryGetValue(order.Id, out var total)
                ? total
                : null;

            return new RepairOrderListRow(
                order.Id,
                order.RoNumber,
                order.Customer?.Name ?? "Unknown customer",
                order.Customer?.CustomerType ?? CustomerType.Individual,
                order.Vehicle?.PlateNumber ?? "—",
                order.Vehicle?.Make ?? string.Empty,
                order.Vehicle?.Model ?? string.Empty,
                order.Vehicle?.ModelYear ?? 0,
                technicianName,
                order.Technician?.TechnicianNo ?? "—",
                order.Status,
                order.Status.ToDisplayText(),
                estimateTotal,
                order.UpdatedAt,
                order.Branch?.Name ?? "—",
                order.Branch?.BranchCode ?? "—");
        }).ToList();

        return new RepairOrderPage(rows, totalCount, page, pageSize);
    }

    public async Task<JobCardEncodingContext?> GetJobCardEncodingAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        var canViewAll = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var userBranchId = canViewAll
            ? _currentUser.BranchId
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.RepairOrders
            .AsNoTracking()
            .Include(r => r.Branch)
            .Include(r => r.Customer)
            .Include(r => r.Vehicle)
            .Include(r => r.Technician)
            .Include(r => r.CreatedByUser)
            .Where(r => r.Id == repairOrderId);

        if (!canViewAll && userBranchId is int scopedBranchId)
        {
            query = query.Where(r => r.BranchId == scopedBranchId);
        }

        var repairOrder = await query.FirstOrDefaultAsync(cancellationToken);

        if (repairOrder is null || repairOrder.Customer is null || repairOrder.Vehicle is null)
        {
            return null;
        }

        var branchId = repairOrder.BranchId;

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
            .Include(s => s.Category)
            .Where(s => s.Status == ServiceStatus.Active)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);

        var parts = await dbContext.Parts
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Status == PartStatus.Active)
            .Include(p => p.Stocks.Where(stock => stock.BranchId == branchId))
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

        var statusHistory = await dbContext.RepairOrderStatusHistory
            .AsNoTracking()
            .Include(history => history.ChangedByUser)
            .Where(history => history.RepairOrderId == repairOrderId)
            .OrderByDescending(history => history.CreatedAt)
            .ThenByDescending(history => history.Id)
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
            existingPartLines,
            statusHistory.Select(history => new JobCardStatusHistoryRow(
                history.ToStatus,
                history.ToStatus.ToDisplayText(),
                history.ChangedByUser?.FullName ?? "System",
                history.CreatedAt,
                history.Remarks)).ToList());
    }

    public async Task<RepairOrderCompletionContext?> GetCompletionContextAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RepairOrdersView);

        var canViewAll = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var userBranchId = canViewAll
            ? _currentUser.BranchId
            : (_currentUser.BranchId
                ?? throw new InvalidOperationException("The current user has no branch assigned."));

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.RepairOrders
            .AsNoTracking()
            .Include(order => order.Branch)
            .Include(order => order.Customer)
            .Include(order => order.Vehicle)
            .Include(order => order.Technician)
            .Include(order => order.CompletedByUser)
            .Where(order => order.Id == repairOrderId);

        if (!canViewAll && userBranchId is int scopedBranchId)
        {
            query = query.Where(order => order.BranchId == scopedBranchId);
        }

        var repairOrder = await query.FirstOrDefaultAsync(cancellationToken);

        if (repairOrder is null || repairOrder.Customer is null || repairOrder.Vehicle is null)
        {
            return null;
        }

        var estimateId = await dbContext.Estimates
            .AsNoTracking()
            .Where(estimate => estimate.RepairOrderId == repairOrderId)
            .OrderByDescending(estimate => estimate.VersionNo)
            .Select(estimate => (int?)estimate.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var laborLines = estimateId is null
            ? new List<RepairOrderLabor>()
            : await dbContext.RepairOrderLabor
                .AsNoTracking()
                .Include(line => line.Service)
                    .ThenInclude(service => service!.Category)
                .Where(line =>
                    line.EstimateId == estimateId &&
                    line.RepairOrderId == repairOrderId &&
                    !line.IsDeleted &&
                    line.Status == (int)RepairOrderLineStatus.Approved)
                .OrderBy(line => line.Id)
                .ToListAsync(cancellationToken);

        var partLines = estimateId is null
            ? new List<RepairOrderPart>()
            : await dbContext.RepairOrderParts
                .AsNoTracking()
                .Include(line => line.Part)
                    .ThenInclude(part => part!.Category)
                .Where(line =>
                    line.EstimateId == estimateId &&
                    line.RepairOrderId == repairOrderId &&
                    !line.IsDeleted &&
                    line.Status == (int)RepairOrderLineStatus.Approved)
                .OrderBy(line => line.Id)
                .ToListAsync(cancellationToken);

        var diagnosis = await dbContext.Diagnoses
            .AsNoTracking()
            .Where(item => item.RepairOrderId == repairOrderId)
            .OrderByDescending(item => item.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var vehicle = repairOrder.Vehicle;
        var vehicleDescription = string.Join(
            " ",
            new[] { vehicle.Make, vehicle.Model }.Where(value => !string.IsNullOrWhiteSpace(value)));

        return new RepairOrderCompletionContext(
            repairOrder.Id,
            repairOrder.RoNumber,
            repairOrder.Status,
            repairOrder.Status.ToDisplayText(),
            repairOrder.Branch?.Name ?? "Unknown branch",
            repairOrder.Branch?.BranchCode ?? string.Empty,
            repairOrder.Customer.Name,
            repairOrder.Customer.CustomerNo,
            repairOrder.Customer.CustomerType == CustomerType.Company,
            vehicle.PlateNumber,
            vehicleDescription,
            vehicle.ModelYear,
            TechnicianFullName(repairOrder.Technician),
            repairOrder.Technician?.TechnicianNo ?? string.Empty,
            diagnosis?.SubmittedAt ?? diagnosis?.DiagnosedAt ?? diagnosis?.UpdatedAt,
            repairOrder.CompletionNote,
            repairOrder.CompletedAt,
            repairOrder.CompletedByUser?.FullName,
            laborLines.Select(line => new RepairOrderCompletionLaborRow(
                line.Id,
                line.Description,
                line.Service?.Category?.Name ?? (line.IsCustom ? "Custom service" : "Service"),
                line.EstimatedHours,
                line.ActualHours)).ToList(),
            partLines.Select(line => new RepairOrderCompletionPartRow(
                line.Id,
                line.Description,
                line.Part?.PartNo ?? "—",
                BuildPartMeta(line),
                line.PartId is not null,
                line.Quantity,
                line.QuantityIssued,
                line.QuantityUsed)).ToList());
    }

    public async Task CompleteAsync(
        CompleteRepairOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureCompleter();

        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("The current user could not be identified.");
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        var completionNote = string.IsNullOrWhiteSpace(request.CompletionNote)
            ? null
            : request.CompletionNote.Trim();

        if (completionNote is { Length: > 1000 })
        {
            throw new InvalidOperationException(
                "The completion note must be 1,000 characters or fewer.");
        }

        var laborInputs = request.LaborLines ?? Array.Empty<CompleteRepairOrderLaborInput>();
        var partInputs = request.PartLines ?? Array.Empty<CompleteRepairOrderPartInput>();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .FirstOrDefaultAsync(
                order => order.Id == request.RepairOrderId && order.BranchId == branchId,
                cancellationToken)
            ?? throw new InvalidOperationException("The repair order was not found in your branch.");

        if ((RepairOrderStatus)repairOrder.Status != RepairOrderStatus.InProgress)
        {
            throw new InvalidOperationException(
                "Only in-progress repair orders can be completed.");
        }

        var estimateId = await dbContext.Estimates
            .Where(estimate => estimate.RepairOrderId == repairOrder.Id)
            .OrderByDescending(estimate => estimate.VersionNo)
            .Select(estimate => (int?)estimate.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "The approved estimate for this repair order could not be found.");

        var laborLines = await dbContext.RepairOrderLabor
            .Where(line =>
                line.EstimateId == estimateId &&
                line.RepairOrderId == repairOrder.Id &&
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved)
            .ToListAsync(cancellationToken);

        var partLines = await dbContext.RepairOrderParts
            .Where(line =>
                line.EstimateId == estimateId &&
                line.RepairOrderId == repairOrder.Id &&
                !line.IsDeleted &&
                line.Status == (int)RepairOrderLineStatus.Approved)
            .ToListAsync(cancellationToken);

        var laborById = laborLines.ToDictionary(line => line.Id);
        var partById = partLines.ToDictionary(line => line.Id);

        if (laborInputs.Any(input => !laborById.ContainsKey(input.RepairOrderLaborId)) ||
            laborInputs.Select(input => input.RepairOrderLaborId).Distinct().Count() != laborInputs.Count)
        {
            throw new InvalidOperationException(
                "The labor hours do not match the approved service lines.");
        }

        if (partInputs.Any(input => !partById.ContainsKey(input.RepairOrderPartId)) ||
            partInputs.Select(input => input.RepairOrderPartId).Distinct().Count() != partInputs.Count)
        {
            throw new InvalidOperationException(
                "The used quantities do not match the approved part lines.");
        }

        if (laborLines.Any(line => laborInputs.All(input => input.RepairOrderLaborId != line.Id)))
        {
            throw new InvalidOperationException("Enter actual hours for every approved service line.");
        }

        if (partLines.Any(line => partInputs.All(input => input.RepairOrderPartId != line.Id)))
        {
            throw new InvalidOperationException("Enter used quantities for every approved part line.");
        }

        var notIssued = partLines
            .Where(line => line.QuantityIssued < line.Quantity)
            .ToList();

        if (notIssued.Count > 0)
        {
            throw new InvalidOperationException(
                "Issue the remaining parts first, then complete the repair order.");
        }

        var now = DateTime.UtcNow;
        var returnedTotal = 0;
        var returnedDescriptions = new List<string>();

        foreach (var input in laborInputs)
        {
            var line = laborById[input.RepairOrderLaborId];

            if (input.ActualHours <= 0 || input.ActualHours > 999.99m)
            {
                throw new InvalidOperationException(
                    $"Enter actual hours greater than zero for {line.Description}.");
            }

            line.ActualHours = input.ActualHours;
            line.UpdatedAt = now;
        }

        foreach (var input in partInputs)
        {
            var line = partById[input.RepairOrderPartId];

            if (input.QuantityUsed < 0 || input.QuantityUsed > line.QuantityIssued)
            {
                throw new InvalidOperationException(
                    $"Used quantity for {line.Description} must be between 0 and {line.QuantityIssued}.");
            }

            var returnedQuantity = line.QuantityIssued - input.QuantityUsed;

            line.QuantityUsed = input.QuantityUsed;
            line.UpdatedAt = now;

            if (returnedQuantity <= 0)
            {
                continue;
            }

            if (line.PartId is not int partId)
            {
                throw new InvalidOperationException(
                    $"Return the unused quantity for {line.Description} manually because it is not linked to a catalog part.");
            }

            await _stockService.PostWithoutApprovalAsync(
                dbContext,
                new StockMovementRequest(
                    branchId,
                    partId,
                    MovementType.Return,
                    returnedQuantity,
                    StockReferenceType.RepairOrderPart,
                    line.Id,
                    $"Unused parts returned from {repairOrder.RoNumber}."),
                approvedBy: userId,
                cancellationToken);

            returnedTotal += returnedQuantity;
            returnedDescriptions.Add($"{line.Description} x{returnedQuantity}");
        }

        repairOrder.Status = (int)RepairOrderStatus.Completed;
        repairOrder.CompletionNote = completionNote;
        repairOrder.CompletedAt = now;
        repairOrder.CompletedBy = userId;
        repairOrder.UpdatedAt = now;

        var historyRemarks = completionNote is { Length: <= 255 }
            ? completionNote
            : "Repair order completed.";

        dbContext.RepairOrderStatusHistory.Add(new RepairOrderStatusHistory
        {
            RepairOrderId = repairOrder.Id,
            FromStatus = (int)RepairOrderStatus.InProgress,
            ToStatus = (int)RepairOrderStatus.Completed,
            ChangedBy = userId,
            Remarks = historyRemarks,
            CreatedAt = now
        });

        var returnedSummary = returnedDescriptions.Count == 0
            ? "No unused parts were returned."
            : $"Returned to stock: {string.Join(", ", returnedDescriptions)}.";

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Completed",
            TableName = "RepairOrders",
            RecordId = repairOrder.Id,
            RecordLabel = repairOrder.RoNumber,
            Description = Truncate(
                $"Repair order completed. {returnedSummary}",
                500),
            OldValues = $"{{\"Status\":{(int)RepairOrderStatus.InProgress}}}",
            NewValues =
                $"{{\"Status\":{(int)RepairOrderStatus.Completed}," +
                $"\"ReturnedQuantity\":{returnedTotal}," +
                $"\"CompletionNote\":\"{Escape(completionNote)}\"}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
        repairOrder.UpdatedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        UpdateRepairOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.RepairOrdersAssign);

        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("The current user could not be identified.");
        var branchId = _currentUser.BranchId
            ?? throw new InvalidOperationException("The current user has no branch assigned.");

        var complaint = request.Complaint?.Trim() ?? string.Empty;
        var requestedService = request.RequestedService?.Trim() ?? string.Empty;

        if (complaint.Length == 0 || complaint.Length > 500)
        {
            throw new InvalidOperationException("Enter a complaint up to 500 characters.");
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

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var repairOrder = await dbContext.RepairOrders
            .FirstOrDefaultAsync(order => order.Id == request.RepairOrderId && order.BranchId == branchId, cancellationToken)
            ?? throw new InvalidOperationException("The repair order was not found in your branch.");

        if (!((RepairOrderStatus)repairOrder.Status).IsOpen())
        {
            throw new InvalidOperationException(
                "Closed repair orders cannot be edited.");
        }

        var technician = await dbContext.Technicians
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == request.TechnicianId, cancellationToken)
            ?? throw new InvalidOperationException("The selected technician no longer exists.");

        if (technician.BranchId != branchId || technician.Status != TechnicianStatus.Active)
        {
            throw new InvalidOperationException(
                "Select an active technician from your branch.");
        }

        var now = DateTime.UtcNow;
        var oldValues =
            $"{{\"Complaint\":\"{Escape(repairOrder.Complaint)}\"," +
            $"\"RequestedService\":\"{Escape(repairOrder.RequestedService)}\"," +
            $"\"MileageIn\":{repairOrder.MileageIn},\"TechnicianId\":{repairOrder.TechnicianId}}}";

        repairOrder.Complaint = complaint;
        repairOrder.RequestedService = requestedService;
        repairOrder.MileageIn = request.MileageIn;
        repairOrder.TechnicianId = technician.Id;
        repairOrder.UpdatedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = branchId,
            UserId = userId,
            Action = "Updated",
            TableName = "RepairOrders",
            RecordId = repairOrder.Id,
            RecordLabel = repairOrder.RoNumber,
            Description = "Repair order details updated.",
            OldValues = oldValues,
            NewValues =
                $"{{\"Complaint\":\"{Escape(complaint)}\"," +
                $"\"RequestedService\":\"{Escape(requestedService)}\"," +
                $"\"MileageIn\":{request.MileageIn},\"TechnicianId\":{technician.Id}}}",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CancelAsync(
        CancelRepairOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0 || reason.Length > 255)
        {
            throw new InvalidOperationException("Enter a cancellation reason up to 255 characters.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        await _statusWorkflow.ChangeStatusAsync(
            dbContext,
            new ChangeRepairOrderStatusRequest(
                request.RepairOrderId,
                RepairOrderStatus.Cancelled,
                reason),
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task StartWorkAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RepairOrdersRecordWork);

        await _statusWorkflow.ChangeStatusAsync(
            new ChangeRepairOrderStatusRequest(
                repairOrderId,
                RepairOrderStatus.InProgress,
                "Work started."),
            cancellationToken);
    }

    public async Task MarkAwaitingPartsAsync(
        MarkAwaitingPartsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.RepairOrdersRecordWork);

        var lineIds = request.MissingPartLineIds?
            .Distinct()
            .ToList()
            ?? new List<int>();

        if (lineIds.Count == 0)
        {
            throw new InvalidOperationException(
                "Choose at least one missing part line.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var lines = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Where(line =>
                line.RepairOrderId == request.RepairOrderId &&
                !line.IsDeleted &&
                lineIds.Contains(line.Id))
            .ToListAsync(cancellationToken);

        if (lines.Count != lineIds.Count)
        {
            throw new InvalidOperationException(
                "Choose only part lines that belong to this repair order.");
        }

        if (lines.Any(line => line.Status != (int)RepairOrderLineStatus.Approved))
        {
            throw new InvalidOperationException(
                "Only customer-approved part lines can be marked as missing.");
        }

        if (lines.Any(line => line.QuantityIssued >= line.Quantity))
        {
            throw new InvalidOperationException(
                "One or more selected part lines are already fully issued.");
        }

        var missing = string.Join(
            ", ",
            lines.Select(line =>
                $"{line.Description} x{line.Quantity - line.QuantityIssued}"));

        var remarks = $"Waiting for parts: {missing}";
        if (remarks.Length > 255)
        {
            remarks = $"{remarks[..252]}...";
        }

        await _statusWorkflow.ChangeStatusAsync(
            dbContext,
            new ChangeRepairOrderStatusRequest(
                request.RepairOrderId,
                RepairOrderStatus.AwaitingParts,
                remarks),
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static string Escape(string? value) =>
        (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string TechnicianFullName(Technician? technician) =>
        technician is null
            ? "Unassigned"
            : $"{technician.FirstName} {technician.LastName}".Trim();

    private static string BuildPartMeta(RepairOrderPart line)
    {
        if (line.PartId is null || line.IsSpecialOrder)
        {
            return "Special order";
        }

        return string.Join(
            " · ",
            new[] { line.Part?.PartNo, line.Part?.Category?.Name }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private void EnsureCompleter()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !CompletionRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only a Service Advisor or Branch Manager can complete a repair order.");
        }

        _currentUser.EnsurePermission(Permissions.RepairOrdersComplete);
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
