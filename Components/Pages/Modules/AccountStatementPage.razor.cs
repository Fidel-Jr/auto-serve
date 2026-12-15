using AutoServe.Entities.Billing;
using AutoServe.Services.Customers;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class AccountStatementPage
{
    [Parameter]
    public int CustomerId { get; set; }

    private AccountStatement? statement;
    private bool isLoading = true;
    private string? errorMessage;

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            statement = await Controller.GetAccountStatementAsync(CustomerId);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, h:mm tt");
    }
}
