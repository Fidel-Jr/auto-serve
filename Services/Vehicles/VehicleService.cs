using System.Data;
using AutoServe.Data;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Vehicles;

public sealed record VehicleBranchOption(int Id, string Name, string BranchCode);

public sealed record VehicleListFilter(
    string? Search,
    VehicleType? VehicleType,
    CustomerType? OwnerType,
    VehicleStatus? Status,
    int Page,
    int PageSize,
    int? BranchId = null);

public sealed record VehicleListStats(int Total, int Company, int Individual);

public sealed record VehiclePage(IReadOnlyList<Vehicle> Items, int TotalCount, int Page, int PageSize);

public interface IVehicleService
{
    Task<VehicleListStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VehicleBranchOption>> GetBranchesAsync(CancellationToken cancellationToken = default);

    Task<VehiclePage> GetPageAsync(
        VehicleListFilter filter,
        CancellationToken cancellationToken = default);

    Task<string> PeekNextVehicleNumberAsync(CancellationToken cancellationToken = default);

    Task<Vehicle?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Vehicle> CreateAsync(
        Vehicle vehicle,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<Vehicle> UpdateAsync(
        int id,
        Vehicle vehicle,
        CancellationToken cancellationToken = default);
}

public sealed class VehicleService : IVehicleService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;

    public VehicleService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
    }

    public Task<string> PeekNextVehicleNumberAsync(CancellationToken cancellationToken = default) =>
        _documentNumbers.PeekNextAsync(DocumentTypes.Vehicle, cancellationToken);

    public async Task<Vehicle> CreateAsync(
        Vehicle vehicle,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vehicle);

        _currentUser.EnsurePermission(Permissions.VehiclesCreate);

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        try
        {
            return await _documentNumbers.ExecuteWithRetryAsync(
                () => CreateOnceAsync(vehicle, branchId, cancellationToken),
                cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new InvalidOperationException(
                exception.ToString().Contains("PlateNumber", StringComparison.OrdinalIgnoreCase)
                    ? "A vehicle with this plate number already exists."
                    : "This vehicle number is already taken. Please try again.",
                exception);
        }
    }

    private async Task<Vehicle> CreateOnceAsync(
        Vehicle vehicle,
        int branchId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var now = DateTime.UtcNow;

        var entity = new Vehicle
        {
            VehicleNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Vehicle, branchId, cancellationToken),
            CustomerId = vehicle.CustomerId,
            PlateNumber = vehicle.PlateNumber?.Trim() ?? string.Empty,
            Make = vehicle.Make?.Trim() ?? string.Empty,
            Model = vehicle.Model?.Trim() ?? string.Empty,
            ModelYear = vehicle.ModelYear,
            VehicleType = vehicle.VehicleType,
            Color = vehicle.Color?.Trim() ?? string.Empty,
            ChassisNumber = vehicle.ChassisNumber?.Trim() ?? string.Empty,
            CurrentMileage = vehicle.CurrentMileage,
            AssignedDriver = vehicle.AssignedDriver?.Trim() ?? string.Empty,
            Status = vehicle.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Vehicles.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return entity;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    public async Task<Vehicle?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Vehicles
            .AsNoTracking()
            .Include(v => v.Customer)
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);
    }

    public async Task<Vehicle> UpdateAsync(
        int id,
        Vehicle vehicle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vehicle);

        _currentUser.EnsurePermission(Permissions.VehiclesEdit);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Vehicles
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The vehicle no longer exists.");

        entity.CustomerId = vehicle.CustomerId;
        entity.PlateNumber = vehicle.PlateNumber?.Trim() ?? string.Empty;
        entity.Make = vehicle.Make?.Trim() ?? string.Empty;
        entity.Model = vehicle.Model?.Trim() ?? string.Empty;
        entity.ModelYear = vehicle.ModelYear;
        entity.VehicleType = vehicle.VehicleType;
        entity.Color = vehicle.Color?.Trim() ?? string.Empty;
        entity.ChassisNumber = vehicle.ChassisNumber?.Trim() ?? string.Empty;
        entity.CurrentMileage = vehicle.CurrentMileage;
        entity.AssignedDriver = vehicle.AssignedDriver?.Trim() ?? string.Empty;
        entity.Status = vehicle.Status;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new InvalidOperationException(
                exception.ToString().Contains("PlateNumber", StringComparison.OrdinalIgnoreCase)
                    ? "A vehicle with this plate number already exists."
                    : "This vehicle could not be saved because a unique value is already taken.",
                exception);
        }

        return entity;
    }

    public async Task<VehicleListStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var vehicles = dbContext.Vehicles.AsNoTracking();

        var total = await vehicles.CountAsync(cancellationToken);
        var company = await vehicles.CountAsync(
            v => v.Customer!.CustomerType == CustomerType.Company, cancellationToken);
        var individual = await vehicles.CountAsync(
            v => v.Customer!.CustomerType == CustomerType.Individual, cancellationToken);

        return new VehicleListStats(total, company, individual);
    }

    public async Task<IReadOnlyList<VehicleBranchOption>> GetBranchesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted)
            .OrderBy(b => b.Name)
            .Select(b => new VehicleBranchOption(b.Id, b.Name, b.BranchCode))
            .ToListAsync(cancellationToken);
    }

    public async Task<VehiclePage> GetPageAsync(
        VehicleListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Vehicles
            .AsNoTracking()
            .Include(v => v.Customer)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(v =>
                EF.Functions.Like(v.VehicleNo, pattern) ||
                EF.Functions.Like(v.PlateNumber, pattern) ||
                EF.Functions.Like(v.Make, pattern) ||
                EF.Functions.Like(v.Model, pattern) ||
                EF.Functions.Like(v.Customer!.Name, pattern));
        }

        if (filter.VehicleType is not null)
        {
            query = query.Where(v => v.VehicleType == filter.VehicleType);
        }

        if (filter.OwnerType is not null)
        {
            query = query.Where(v => v.Customer!.CustomerType == filter.OwnerType);
        }

        if (filter.Status is not null)
        {
            query = query.Where(v => v.Status == filter.Status);
        }

        if (filter.BranchId is > 0)
        {
            var branchId = filter.BranchId.Value;
            query = query.Where(v =>
                dbContext.RepairOrders.Any(ro => ro.VehicleId == v.Id && ro.BranchId == branchId));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(v => v.VehicleNo)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new VehiclePage(items, totalCount, page, pageSize);
    }
}
