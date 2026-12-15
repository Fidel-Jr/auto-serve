using AutoServe.Entities.Billing;
using AutoServe.Services.PointOfSale;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class PosTransactionDetail
{
    [Parameter]
    public int Id { get; set; }

    private AutoServe.Services.PointOfSale.PosTransactionDetailView? transaction;
    private string errorMessage = string.Empty;
    private bool isLoading = true;

    private bool showRefundDialog;
    private bool isRequestingRefund;
    private decimal? refundAmount;
    private string? refundReason;
    private string? refundError;

    private int ItemUnitCount => transaction?.Items.Sum(item => item.Quantity) ?? 0;

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        errorMessage = string.Empty;
        isLoading = true;

        try
        {
            transaction = await Controller.GetTransactionAsync(Id);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void OpenRefundDialog()
    {
        refundError = null;
        refundAmount = transaction?.AmountPaid;
        refundReason = null;
        showRefundDialog = true;
    }

    private void CloseRefundDialog()
    {
        if (isRequestingRefund)
        {
            return;
        }

        showRefundDialog = false;
    }

    private async Task RequestRefundAsync()
    {
        if (transaction is null || transaction.InvoiceId is not int invoiceId ||
            refundAmount is not > 0m || refundAmount > transaction.AmountPaid ||
            string.IsNullOrWhiteSpace(refundReason))
        {
            return;
        }

        isRequestingRefund = true;
        refundError = null;

        try
        {
            await Controller.RequestRefundAsync(
                invoiceId, refundAmount.Value, refundReason!.Trim());
            showRefundDialog = false;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            refundError = ex.Message;
        }
        finally
        {
            isRequestingRefund = false;
        }
    }

    private static string CountLabel(int count, string singular) =>
        count == 1 ? $"1 {singular}" : $"{count} {singular}s";

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy 'at' h:mm tt");
    }

    private static string Peso(decimal value) =>
        $"\u20B1{value:N2}";
}
