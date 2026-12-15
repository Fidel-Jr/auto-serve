using System.Security.Claims;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class Vehicles
{
    [Parameter] public int? Id { get; set; }

    private readonly List<Customer> customers = new();
    private Customer? selectedCustomer;
    private string ownerSearch = string.Empty;
    private bool isLoadingCustomers = true;
    private int searchVersion;

    private string vehicleNumberPreview = "—";
    private string plateNumber = string.Empty;
    private VehicleType? vehicleType = VehicleType.Car;
    private string make = string.Empty;
    private string model = string.Empty;
    private string modelYear = string.Empty;
    private string color = string.Empty;
    private string chassis = string.Empty;
    private string mileage = string.Empty;
    private string assignedDriver = string.Empty;
    private VehicleStatus status = VehicleStatus.Active;

    private int branchId;
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();
    private string? successMessage;

    private bool IsCompanyOwner => selectedCustomer?.CustomerType == CustomerType.Company;
    private string? SelectedOwnerName => selectedCustomer?.Name;

    private bool IsEdit => Id is > 0;

    private string SummaryPlate =>
        string.IsNullOrWhiteSpace(plateNumber) ? "—" : plateNumber.Trim();

    private string SummaryVehicle
    {
        get
        {
            var parts = new[] { make?.Trim(), model?.Trim() }
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .ToArray();

            if (parts.Length == 0)
            {
                return "—";
            }

            var name = string.Join(" ", parts);
            return string.IsNullOrWhiteSpace(modelYear) ? name : $"{name} ({modelYear.Trim()})";
        }
    }

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        _ = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out branchId);

        var requiredPermission = IsEdit ? Permissions.VehiclesEdit : Permissions.VehiclesCreate;

        if (!authState.User.HasClaim(PermissionClaims.Type, requiredPermission))
        {
            Navigation.NavigateTo("/vehicles");
            return;
        }

        if (IsEdit)
        {
            await LoadVehicleAsync();
        }
        else
        {
            await RefreshPreviewAsync();
        }

        await LoadCustomersAsync();
    }

    private async Task LoadVehicleAsync()
    {
        errorMessage = null;

        try
        {
            var vehicle = await Controller.GetByIdAsync(Id!.Value);

            if (vehicle is null)
            {
                errorMessage = "That vehicle could not be found. It may have been removed.";
                return;
            }

            vehicleNumberPreview = vehicle.VehicleNo;
            plateNumber = vehicle.PlateNumber;
            vehicleType = vehicle.VehicleType;
            make = vehicle.Make;
            model = vehicle.Model;
            modelYear = vehicle.ModelYear.ToString();
            color = vehicle.Color;
            chassis = vehicle.ChassisNumber;
            mileage = vehicle.CurrentMileage == 0 ? string.Empty : vehicle.CurrentMileage.ToString();
            assignedDriver = vehicle.AssignedDriver;
            status = vehicle.Status;

            if (vehicle.Customer is not null)
            {
                selectedCustomer = vehicle.Customer;
            }
            else if (vehicle.CustomerId > 0)
            {
                selectedCustomer = await Controller.GetCustomerByIdAsync(vehicle.CustomerId);
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The vehicle could not be loaded. Please try again.";
        }
    }

    private async Task RefreshPreviewAsync()
    {
        try
        {
            vehicleNumberPreview = await Controller.PeekNextVehicleNumberAsync();
        }
        catch
        {
            vehicleNumberPreview = "—";
        }
    }

    private Task SearchCustomersAsync() => LoadCustomersAsync();

    private async Task LoadCustomersAsync()
    {
        var version = ++searchVersion;

        isLoadingCustomers = true;

        try
        {
            var results = await Controller.SearchCustomersAsync(ownerSearch);

            if (version != searchVersion)
            {
                return;
            }

            customers.Clear();
            customers.AddRange(results);

            if (selectedCustomer is not null && customers.All(c => c.Id != selectedCustomer.Id))
            {
                customers.Insert(0, selectedCustomer);
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
        finally
        {
            if (version == searchVersion)
            {
                isLoadingCustomers = false;
            }
        }
    }

    private void SelectOwner(Customer customer)
    {
        selectedCustomer = customer;

        if (!IsCompanyOwner)
        {
            assignedDriver = string.Empty;
        }
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        errors = Controller.ValidateVehicle(
            selectedCustomer,
            plateNumber,
            vehicleType,
            make,
            model,
            modelYear,
            mileage);

        if (errors.Count > 0)
        {
            return;
        }

        if (!IsEdit && branchId <= 0)
        {
            errorMessage = "Cannot determine your branch. Sign in again and retry.";
            return;
        }

        isSaving = true;

        try
        {
            var vehicle = new Vehicle
            {
                CustomerId = selectedCustomer!.Id,
                PlateNumber = plateNumber.Trim(),
                Make = make.Trim(),
                Model = model.Trim(),
                ModelYear = int.Parse(modelYear.Trim()),
                VehicleType = vehicleType ?? VehicleType.Other,
                Color = Clean(color),
                ChassisNumber = Clean(chassis),
                CurrentMileage = string.IsNullOrWhiteSpace(mileage) ? 0 : int.Parse(mileage.Trim()),
                AssignedDriver = IsCompanyOwner ? Clean(assignedDriver) : string.Empty,
                Status = status
            };

            if (IsEdit)
            {
                var updated = await Controller.UpdateAsync(Id!.Value, vehicle);
                successMessage = $"Vehicle {updated.VehicleNo} ({updated.PlateNumber}) saved.";
                Navigation.NavigateTo($"/vehicles/{updated.Id}");
                return;
            }

            var created = await Controller.CreateAsync(vehicle, branchId);

            successMessage = $"Vehicle {created.VehicleNo} ({created.PlateNumber}) saved.";
            ResetForm();
            await RefreshPreviewAsync();
            await LoadCustomersAsync();
        }
        catch (InvalidOperationException exception)
        {
            errorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The vehicle could not be saved. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;

    private void ResetForm()
    {
        selectedCustomer = null;
        ownerSearch = string.Empty;
        plateNumber = string.Empty;
        vehicleType = VehicleType.Car;
        make = string.Empty;
        model = string.Empty;
        modelYear = string.Empty;
        color = string.Empty;
        chassis = string.Empty;
        mileage = string.Empty;
        assignedDriver = string.Empty;
        status = VehicleStatus.Active;
        errors = Array.Empty<string>();
        errorMessage = null;
    }

    private static string BranchSuffix(ClaimsPrincipal user)
    {
        var branch = user.FindFirst("branch")?.Value;
        return string.IsNullOrWhiteSpace(branch) ? string.Empty : $", {branch}";
    }
}
