using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Customers;
using AutoServe.Services.Vehicles;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Vehicles module, coordinating between the Blazor views and vehicle/customer services.
/// </summary>
public sealed class VehiclesController
{
    private readonly IVehicleService _vehicleService;
    private readonly ICustomerService _customerService;

    public VehiclesController(IVehicleService vehicleService, ICustomerService customerService)
    {
        _vehicleService = vehicleService;
        _customerService = customerService;
    }

    public Task<VehicleListStats> GetStatsAsync() =>
        _vehicleService.GetStatsAsync();

    public Task<IReadOnlyList<VehicleBranchOption>> GetBranchesAsync() =>
        _vehicleService.GetBranchesAsync();

    public Task<VehiclePage> GetPageAsync(VehicleListFilter filter) =>
        _vehicleService.GetPageAsync(filter);

    public Task<Vehicle?> GetByIdAsync(int id) =>
        _vehicleService.GetByIdAsync(id);

    public Task<string> PeekNextVehicleNumberAsync() =>
        _vehicleService.PeekNextVehicleNumberAsync();

    public Task<IReadOnlyList<Customer>> SearchCustomersAsync(string query) =>
        _customerService.SearchAsync(query);

    public async Task<Customer?> GetCustomerByIdAsync(int customerId)
    {
        var detail = await _customerService.GetDetailAsync(customerId);
        return detail?.Customer;
    }

    public Task<Vehicle> CreateAsync(Vehicle vehicle, int branchId) =>
        _vehicleService.CreateAsync(vehicle, branchId);

    public Task<Vehicle> UpdateAsync(int id, Vehicle vehicle) =>
        _vehicleService.UpdateAsync(id, vehicle);

    public List<string> ValidateVehicle(
        Customer? selectedCustomer,
        string plateNumber,
        VehicleType? vehicleType,
        string make,
        string model,
        string modelYear,
        string mileage)
    {
        var results = new List<string>();

        if (selectedCustomer is null)
        {
            results.Add("Select the customer who owns this vehicle.");
        }

        if (string.IsNullOrWhiteSpace(plateNumber))
        {
            results.Add("Plate number is required.");
        }

        if (vehicleType is null)
        {
            results.Add("Vehicle type is required.");
        }

        if (string.IsNullOrWhiteSpace(make))
        {
            results.Add("Make is required.");
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            results.Add("Model is required.");
        }

        if (string.IsNullOrWhiteSpace(modelYear))
        {
            results.Add("Model year is required.");
        }
        else if (!int.TryParse(modelYear.Trim(), out var year) || year < 1900 || year > DateTime.UtcNow.Year + 1)
        {
            results.Add($"Enter a valid model year between 1900 and {DateTime.UtcNow.Year + 1}.");
        }

        if (!string.IsNullOrWhiteSpace(mileage))
        {
            if (!int.TryParse(mileage.Trim(), out var currentMileage) || currentMileage < 0)
            {
                results.Add("Current mileage must be a whole, non-negative number.");
            }
        }

        return results;
    }
}
