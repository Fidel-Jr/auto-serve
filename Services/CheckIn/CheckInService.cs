using AutoServe.Data;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.CheckIn;

public sealed record CheckInCustomerOption(Customer Customer, int VehicleCount);

public sealed record CheckInVehicleOption(Vehicle Vehicle, Customer Customer);

public sealed record CheckInSearchResult(
    IReadOnlyList<CheckInCustomerOption> Customers,
    IReadOnlyList<CheckInVehicleOption> Vehicles)
{
    public static readonly CheckInSearchResult Empty =
        new(Array.Empty<CheckInCustomerOption>(), Array.Empty<CheckInVehicleOption>());
}

public interface ICheckInService
{
    Task<IReadOnlyList<CheckInCustomerOption>> GetRecentCustomersAsync(
        int limit = 3,
        CancellationToken cancellationToken = default);

    Task<CheckInSearchResult> SearchAsync(
        string? search,
        int limitPerGroup = 8,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CheckInVehicleOption>> GetCustomerVehiclesAsync(
        int customerId,
        CancellationToken cancellationToken = default);
}

public sealed class CheckInService : ICheckInService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;

    public CheckInService(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<CheckInCustomerOption>> GetRecentCustomersAsync(
        int limit = 3,
        CancellationToken cancellationToken = default)
    {
        var take = Math.Clamp(limit, 1, 20);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var customers = await dbContext.Customers
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.UpdatedAt)
            .ThenBy(c => c.CustomerNo)
            .Take(take * 4)
            .ToListAsync(cancellationToken);

        if (customers.Count == 0)
        {
            return Array.Empty<CheckInCustomerOption>();
        }

        var counts = await GetVehicleCountsAsync(
            dbContext, customers.Select(c => c.Id).ToList(), cancellationToken);

        return customers
            .Select(customer => new CheckInCustomerOption(
                customer,
                counts.TryGetValue(customer.Id, out var count) ? count : 0))
            .Where(option => option.VehicleCount > 0)
            .Take(take)
            .ToList();
    }

    public async Task<CheckInSearchResult> SearchAsync(
        string? search,
        int limitPerGroup = 8,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return CheckInSearchResult.Empty;
        }

        var take = Math.Clamp(limitPerGroup, 1, 25);
        var pattern = $"%{search.Trim()}%";

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var customers = await dbContext.Customers
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .Where(c =>
                EF.Functions.Like(c.Name, pattern) ||
                EF.Functions.Like(c.CustomerNo, pattern) ||
                EF.Functions.Like(c.ContactNumber, pattern))
            .OrderBy(c => c.Name)
            .ThenBy(c => c.CustomerNo)
            .Take(take)
            .ToListAsync(cancellationToken);

        var counts = await GetVehicleCountsAsync(
            dbContext, customers.Select(c => c.Id).ToList(), cancellationToken);

        var customerOptions = customers
            .Select(customer => new CheckInCustomerOption(
                customer,
                counts.TryGetValue(customer.Id, out var count) ? count : 0))
            .ToList();

        var vehicles = await dbContext.Vehicles
            .AsNoTracking()
            .Include(v => v.Customer)
            .Where(v => !v.IsDeleted && v.Customer != null && !v.Customer.IsDeleted)
            .Where(v =>
                EF.Functions.Like(v.PlateNumber, pattern) ||
                EF.Functions.Like(v.VehicleNo, pattern) ||
                EF.Functions.Like(v.Make, pattern) ||
                EF.Functions.Like(v.Model, pattern) ||
                EF.Functions.Like(v.Customer!.Name, pattern) ||
                EF.Functions.Like(v.Customer!.CustomerNo, pattern))
            .OrderBy(v => v.PlateNumber)
            .Take(take)
            .ToListAsync(cancellationToken);

        var vehicleOptions = vehicles
            .Where(v => v.Customer is not null)
            .Select(v => new CheckInVehicleOption(v, v.Customer!))
            .ToList();

        return new CheckInSearchResult(customerOptions, vehicleOptions);
    }

    public async Task<IReadOnlyList<CheckInVehicleOption>> GetCustomerVehiclesAsync(
        int customerId,
        CancellationToken cancellationToken = default)
    {
        if (customerId <= 0)
        {
            return Array.Empty<CheckInVehicleOption>();
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var vehicles = await dbContext.Vehicles
            .AsNoTracking()
            .Include(v => v.Customer)
            .Where(v => !v.IsDeleted && v.CustomerId == customerId &&
                        v.Customer != null && !v.Customer.IsDeleted)
            .OrderBy(v => v.PlateNumber)
            .ThenBy(v => v.VehicleNo)
            .ToListAsync(cancellationToken);

        return vehicles
            .Where(v => v.Customer is not null)
            .Select(v => new CheckInVehicleOption(v, v.Customer!))
            .ToList();
    }

    private static async Task<Dictionary<int, int>> GetVehicleCountsAsync(
        AppDbContext dbContext,
        IReadOnlyList<int> customerIds,
        CancellationToken cancellationToken)
    {
        if (customerIds.Count == 0)
        {
            return new Dictionary<int, int>();
        }

        return await dbContext.Vehicles
            .AsNoTracking()
            .Where(v => !v.IsDeleted && customerIds.Contains(v.CustomerId))
            .GroupBy(v => v.CustomerId)
            .Select(group => new { CustomerId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.CustomerId, row => row.Count, cancellationToken);
    }
}
