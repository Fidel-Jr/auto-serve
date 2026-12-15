using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Vehicles;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class VehiclesList
{
    private const int PageSize = 10;

    private VehicleListStats stats = new(0, 0, 0);
    private VehiclePage? result;
    private string search = string.Empty;
    private string vehicleTypeFilter = string.Empty;
    private string ownerTypeFilter = string.Empty;
    private string statusFilter = string.Empty;
    private string branchFilter = string.Empty;
    private bool canSelectBranch;
    private bool canCreateVehicle;
    private bool canEditVehicle;
    private bool canCreateRepairOrder;
    private IReadOnlyList<VehicleBranchOption> branches = Array.Empty<VehicleBranchOption>();
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

    private int StartItem => result is null || result.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int EndItem => result is null
        ? 0
        : Math.Min(page * PageSize, result.TotalCount);

    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        canSelectBranch = CurrentUser.HasPermission(Permissions.BranchesViewAll);
        canCreateVehicle = CurrentUser.HasPermission(Permissions.VehiclesCreate);
        canEditVehicle = CurrentUser.HasPermission(Permissions.VehiclesEdit);
        canCreateRepairOrder = CurrentUser.HasPermission(Permissions.RepairOrdersCreate);

        try
        {
            stats = await Controller.GetStatsAsync();
            if (canSelectBranch)
            {
                branches = await Controller.GetBranchesAsync();
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        await LoadAsync();
    }

    private async Task ChangePageAsync(int delta)
    {
        var target = page + delta;

        if (target < 1 || target > TotalPages)
        {
            return;
        }

        page = target;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var version = ++loadVersion;

        isLoading = true;
        errorMessage = null;

        try
        {
            var filter = new VehicleListFilter(
                search,
                ParseEnum<VehicleType>(vehicleTypeFilter),
                ParseEnum<CustomerType>(ownerTypeFilter),
                ParseEnum<VehicleStatus>(statusFilter),
                page,
                PageSize,
                int.TryParse(branchFilter, out var branchId) ? branchId : null);

            var loaded = await Controller.GetPageAsync(filter);

            if (version != loadVersion)
            {
                return;
            }

            result = loaded;
        }
        catch (Exception exception)
        {
            if (version != loadVersion)
            {
                return;
            }

            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Vehicles could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : null;

    private static string VehicleMeta(Vehicle vehicle) =>
        string.IsNullOrWhiteSpace(vehicle.Color)
            ? vehicle.ModelYear.ToString()
            : $"{vehicle.ModelYear} · {vehicle.Color}";
}
