using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using AutoServe.Services.CheckIn;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class CheckIn
{
    private string search = string.Empty;
    private string branchName = "—";
    private CheckInSearchResult? result;
    private IReadOnlyList<CheckInCustomerOption> recent = Array.Empty<CheckInCustomerOption>();
    private IReadOnlyList<CheckInVehicleOption> customerVehicles = Array.Empty<CheckInVehicleOption>();
    private CheckInCustomerOption? selectedCustomer;
    private CheckInVehicleOption? selectedVehicle;
    private bool isLoadingRecent = true;
    private bool isLoadingSearch;
    private bool isLoadingVehicles;
    private string? errorMessage;
    private int searchVersion;

    private bool CanContinue => selectedCustomer is not null && selectedVehicle is not null;
    private bool canCreateCustomer;
    private bool canCreateVehicle;
    private bool canCheckIn;

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        var branch = authState.User.FindFirst("branch")?.Value;

        canCreateCustomer = authState.User.HasClaim(PermissionClaims.Type, Permissions.CustomersCreate);
        canCreateVehicle = authState.User.HasClaim(PermissionClaims.Type, Permissions.VehiclesCreate);
        canCheckIn = authState.User.HasClaim(PermissionClaims.Type, Permissions.CheckInCreate);

        if (!string.IsNullOrWhiteSpace(branch))
        {
            branchName = branch;
        }

        await LoadRecentAsync();
    }

    private async Task LoadRecentAsync()
    {
        isLoadingRecent = true;

        try
        {
            recent = await Controller.GetRecentCustomersAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            recent = Array.Empty<CheckInCustomerOption>();
        }
        finally
        {
            isLoadingRecent = false;
        }
    }

    private async Task OnSearchChangedAsync()
    {
        var version = ++searchVersion;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(search))
        {
            isLoadingSearch = false;
            result = null;
            return;
        }

        isLoadingSearch = true;

        try
        {
            var loaded = await Controller.SearchCheckInAsync(search);

            if (version != searchVersion)
            {
                return;
            }

            result = loaded;
        }
        catch (Exception exception)
        {
            if (version != searchVersion)
            {
                return;
            }

            System.Diagnostics.Debug.WriteLine(exception);
            result = CheckInSearchResult.Empty;
            errorMessage = "Search could not be completed. Please try again.";
        }
        finally
        {
            if (version == searchVersion)
            {
                isLoadingSearch = false;
            }
        }
    }

    private async Task SelectCustomerAsync(CheckInCustomerOption option)
    {
        if (!IsCustomerSelectable(option))
        {
            return;
        }

        selectedCustomer = option;
        selectedVehicle = null;
        await LoadCustomerVehiclesAsync(option.Customer.Id);
    }

    private async Task SelectVehicleAsync(CheckInVehicleOption option)
    {
        if (!IsVehicleSelectable(option))
        {
            return;
        }

        selectedVehicle = option;
        selectedCustomer = new CheckInCustomerOption(option.Customer, 0);
        await LoadCustomerVehiclesAsync(option.Customer.Id);
    }

    private async Task LoadCustomerVehiclesAsync(int customerId)
    {
        isLoadingVehicles = true;
        customerVehicles = Array.Empty<CheckInVehicleOption>();

        try
        {
            var loaded = await Controller.GetCustomerVehiclesAsync(customerId);
            customerVehicles = loaded;

            if (selectedCustomer is not null)
            {
                selectedCustomer = selectedCustomer with { VehicleCount = loaded.Count };
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The customer's vehicles could not be loaded. Please try again.";
        }
        finally
        {
            isLoadingVehicles = false;
        }
    }

    private void ClearSelection()
    {
        selectedCustomer = null;
        selectedVehicle = null;
        customerVehicles = Array.Empty<CheckInVehicleOption>();
    }

    private void ContinueAsync()
    {
        if (!canCheckIn || !CanContinue)
        {
            return;
        }

        Navigation.NavigateTo(
            $"/check-in/complaint?customerId={selectedCustomer!.Customer.Id}&vehicleId={selectedVehicle!.Vehicle.Id}");
    }

    private static bool IsCustomerSelectable(CheckInCustomerOption option) =>
        option.Customer.Status == CustomerStatus.Active;

    private static bool IsVehicleSelectable(CheckInVehicleOption option) =>
        option.Vehicle.Status == VehicleStatus.Active &&
        option.Customer.Status == CustomerStatus.Active;

    private static string VehicleCountLabel(int count) => count switch
    {
        0 => "No vehicles",
        1 => "1 vehicle",
        _ => $"{count} vehicles"
    };

    private static string VehicleMeta(Vehicle vehicle)
    {
        var description = string.Join(" ", new[] { vehicle.Make, vehicle.Model }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

        return string.IsNullOrWhiteSpace(description)
            ? vehicle.ModelYear.ToString()
            : $"{description} · {vehicle.ModelYear}";
    }

    private static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "?";
        }

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length >= 2
            ? string.Concat(parts[0][0], parts[^1][0]).ToUpperInvariant()
            : name[..Math.Min(2, name.Length)].ToUpperInvariant();
    }

    private static string VehicleInitials(string? plateNumber)
    {
        if (string.IsNullOrWhiteSpace(plateNumber))
        {
            return "—";
        }

        var compact = plateNumber.Replace(" ", string.Empty);

        return compact[..Math.Min(2, compact.Length)].ToUpperInvariant();
    }
}
