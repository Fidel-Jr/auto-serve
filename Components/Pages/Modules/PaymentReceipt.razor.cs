using AutoServe.Entities.Billing;
using AutoServe.Services.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class PaymentReceipt
{
    [Parameter]
    public int Id { get; set; }

    private ReceiptView? receipt;
    private bool isLoading = true;
    private string? errorMessage;

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            receipt = await Controller.GetPaymentReceiptAsync(Id);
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

    private async Task PrintAsync() => await JS.InvokeVoidAsync("autoServePrint");

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy h:mm tt");
    }
}
