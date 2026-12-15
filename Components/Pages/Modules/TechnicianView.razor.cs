using AutoServe.Entities.Technician;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class TechnicianView
{
    [Parameter] public int Id { get; set; }

    private Technician? technician;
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
            technician = await Controller.GetByIdAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The technician could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string StatusText(TechnicianStatus status) => status switch
    {
        TechnicianStatus.Active => "Available",
        TechnicianStatus.OnLeave => "On leave",
        _ => "Inactive"
    };

    private static string Specialization(Technician technician) =>
        string.IsNullOrWhiteSpace(technician.Specialization)
            ? "General mechanic"
            : technician.Specialization;

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string FormatDate(DateOnly value) =>
        value.Year < 1900 ? "—" : value.ToString("MMM d, yyyy");

    private static string FormatDate(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy");
}
