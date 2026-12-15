using AutoServe.Entities.Vehicle;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class VehicleDetail
{
    [Parameter] public int Id { get; set; }

    private Vehicle? vehicle;
    private bool isLoading = true;
    private string? errorMessage;

    protected override async Task OnParametersSetAsync()
    {
        if (Id <= 0)
        {
            isLoading = false;
            return;
        }

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            vehicle = await Controller.GetByIdAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The vehicle could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string FormatDate(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy");
}
