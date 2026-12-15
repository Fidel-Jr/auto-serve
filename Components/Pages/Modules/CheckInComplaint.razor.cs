using System.Security.Claims;
using AutoServe.Services.Auth;
using AutoServe.Services.RepairOrders;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class CheckInComplaint
{
    [SupplyParameterFromQuery(Name = "customerId")]
    public int? CustomerId { get; set; }

    [SupplyParameterFromQuery(Name = "vehicleId")]
    public int? VehicleId { get; set; }

    private CheckInRepairOrderContext? context;
    private string complaint = string.Empty;
    private string requestedService = string.Empty;
    private int mileageIn;
    private int? selectedTechnicianId;
    private string createdByName = "—";
    private bool isLoading = true;
    private bool isCreating;
    private bool canCheckIn;
    private string? errorMessage;

    private bool CanCreate =>
        canCheckIn &&
        context is not null &&
        !string.IsNullOrWhiteSpace(complaint) &&
        mileageIn > 0 &&
        selectedTechnicianId is > 0;

    private string SelectedTechnicianName
    {
        get
        {
            if (selectedTechnicianId is null || context is null)
            {
                return "—";
            }

            var technician = context.Technicians
                .FirstOrDefault(item => item.Id == selectedTechnicianId);

            return technician?.FullName ?? "—";
        }
    }

    private string MileageSummary => mileageIn > 0 ? $"{mileageIn:N0} km" : "—";

    protected override async Task OnParametersSetAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        createdByName = authState.User.FindFirst(ClaimTypes.GivenName)?.Value ?? "—";
        canCheckIn = authState.User.HasClaim(PermissionClaims.Type, Permissions.CheckInCreate);

        if (CustomerId is null or <= 0 || VehicleId is null or <= 0)
        {
            isLoading = false;
            context = null;
            return;
        }

        isLoading = true;
        errorMessage = null;

        try
        {
            context = await Controller.GetCheckInContextAsync(CustomerId.Value, VehicleId.Value);

            if (context is not null)
            {
                mileageIn = context.Vehicle.CurrentMileage;
                selectedTechnicianId = context.Technicians.Count == 1
                    ? context.Technicians[0].Id
                    : null;
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The check-in details could not be loaded. Please try again.";
            context = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void SelectTechnician(int technicianId)
    {
        selectedTechnicianId = technicianId;
    }

    private async Task CreateAsync()
    {
        if (!CanCreate || context is null || isCreating)
        {
            return;
        }

        isCreating = true;
        errorMessage = null;

        try
        {
            var repairOrder = await Controller.CreateRepairOrderAsync(new CreateRepairOrderRequest(
                context.Customer.Id,
                context.Vehicle.Id,
                complaint,
                requestedService,
                mileageIn,
                selectedTechnicianId!.Value));

            Navigation.NavigateTo($"/repair-orders/{repairOrder.Id}");
        }
        catch (UnauthorizedAccessException exception)
        {
            errorMessage = exception.Message;
        }
        catch (InvalidOperationException exception)
        {
            errorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The repair order could not be created. Please try again.";
        }
        finally
        {
            isCreating = false;
        }
    }

    private static string OpenJobsLabel(int count) => count switch
    {
        0 => "No open jobs",
        1 => "1 open job",
        _ => $"{count} open jobs"
    };

    private static string VehicleMeta(AutoServe.Entities.Vehicle.Vehicle vehicle)
    {
        var description = string.Join(" ", new[] { vehicle.Make, vehicle.Model }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

        return string.IsNullOrWhiteSpace(description)
            ? vehicle.ModelYear.ToString()
            : $"{description}, {vehicle.ModelYear}";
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
