using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Customers;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class CustomerDetail
{
    [Parameter] public int Id { get; set; }

    private CustomerProfile? detail;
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
            detail = await Controller.GetDetailAsync(Id);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The customer could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string PaymentTermText(PaymentTerms paymentTerm) => paymentTerm switch
    {
        PaymentTerms.CompanyAccount => "Company account",
        _ => "Pays after service"
    };

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string VehicleMeta(Vehicle vehicle) =>
        string.IsNullOrWhiteSpace(vehicle.Color)
            ? vehicle.ModelYear.ToString()
            : $"{vehicle.ModelYear} · {vehicle.Color}";

    private static string FormatDate(DateTime value) =>
        value.ToLocalTime().ToString("MMM d, yyyy");

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
