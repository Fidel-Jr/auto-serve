using AutoServe.Entities.Billing;
using AutoServe.Services.Billing;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class InvoiceDetail
{
    [Parameter]
    public int Id { get; set; }

    private InvoiceDetailView? invoice;
    private bool isLoading = true;
    private string? errorMessage;
    private bool showPaymentDialog;
    private bool isRecording;
    private string? paymentError;
    private int selectedPaymentMethod = (int)PaymentMethod.Cash;
    private decimal? paymentAmount;
    private decimal? amountTendered;
    private string? referenceNumber;

    private bool showVoidDialog;
    private bool showRefundDialog;
    private bool isRequestingVoid;
    private bool isRequestingRefund;
    private string? voidReason;
    private decimal? refundAmount;
    private string? refundReason;
    private string? voidError;
    private string? refundError;

    private bool CanRequestVoid =>
        CurrentUser.HasPermission(Permissions.BillingRequestVoid) &&
        invoice is not null &&
        invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided &&
        invoice.PaymentStatus != (int)InvoicePaymentStatus.Paid &&
        invoice.AmountPaid == 0m;

    private bool CanRequestRefund =>
        CurrentUser.HasPermission(Permissions.BillingRequestRefund) &&
        invoice is not null &&
        invoice.PaymentStatus != (int)InvoicePaymentStatus.Voided &&
        invoice.AmountPaid > 0m;

    private decimal MaxRefundAmount => invoice?.AmountPaid ?? 0m;

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            invoice = await Controller.GetInvoiceDetailAsync(Id);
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

    private decimal ChangeGiven =>
        paymentAmount is decimal amount && amountTendered is decimal tendered
            ? Math.Max(0m, Math.Round(tendered - amount, 2, MidpointRounding.AwayFromZero))
            : 0m;

    private bool CanSubmitPayment =>
        invoice is not null &&
        paymentAmount is decimal amount &&
        amount > 0m &&
        amount <= invoice.Balance &&
        (selectedPaymentMethod != (int)PaymentMethod.Cash ||
            (amountTendered is decimal tendered && tendered >= amount)) &&
        (selectedPaymentMethod is (int)PaymentMethod.Cash or (int)PaymentMethod.OnAccount ||
            !string.IsNullOrWhiteSpace(referenceNumber));

    private void OpenPaymentDialog()
    {
        paymentError = null;
        selectedPaymentMethod = (int)PaymentMethod.Cash;
        paymentAmount = invoice?.Balance;
        amountTendered = invoice?.Balance;
        referenceNumber = null;
        showPaymentDialog = true;
    }

    private void ClosePaymentDialog()
    {
        if (isRecording)
        {
            return;
        }

        showPaymentDialog = false;
    }

    private void OnPaymentMethodChanged()
    {
        paymentError = null;
        referenceNumber = null;
    }

    private async Task RecordPaymentAsync()
    {
        if (invoice is null || !CanSubmitPayment)
        {
            return;
        }

        isRecording = true;
        paymentError = null;

        try
        {
            var result = await Controller.RecordPaymentAsync(new RecordPaymentRequest(
                invoice.Id,
                selectedPaymentMethod,
                paymentAmount!.Value,
                referenceNumber,
                selectedPaymentMethod == (int)PaymentMethod.Cash ? amountTendered : null));

            Navigation.NavigateTo($"/receipts/{result.PaymentId}");
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            paymentError = exception.Message;
        }
        finally
        {
            isRecording = false;
        }
    }

    private void OpenVoidDialog()
    {
        voidError = null;
        voidReason = null;
        showVoidDialog = true;
    }

    private void CloseVoidDialog()
    {
        if (isRequestingVoid)
        {
            return;
        }

        showVoidDialog = false;
    }

    private async Task RequestVoidAsync()
    {
        if (invoice is null || string.IsNullOrWhiteSpace(voidReason))
        {
            return;
        }

        isRequestingVoid = true;
        voidError = null;

        try
        {
            await Controller.RequestVoidAsync(invoice.Id, voidReason!.Trim());
            showVoidDialog = false;
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            voidError = exception.Message;
        }
        finally
        {
            isRequestingVoid = false;
        }
    }

    private void OpenRefundDialog()
    {
        refundError = null;
        refundAmount = invoice?.AmountPaid;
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
        if (invoice is null || refundAmount is not > 0m ||
            refundAmount > MaxRefundAmount || string.IsNullOrWhiteSpace(refundReason))
        {
            return;
        }

        isRequestingRefund = true;
        refundError = null;

        try
        {
            await Controller.RequestRefundAsync(
                invoice.Id, refundAmount.Value, refundReason!.Trim());
            showRefundDialog = false;
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            refundError = exception.Message;
        }
        finally
        {
            isRequestingRefund = false;
        }
    }

    private async Task ReloadAsync()
    {
        invoice = await Controller.GetInvoiceDetailAsync(Id);
    }

    private static string DueLabel(InvoiceDetailView invoice)
    {
        if (invoice.IsOverdue && invoice.DueDate is DateOnly due)
        {
            var days = Math.Max(0, DateOnly.FromDateTime(DateTime.UtcNow).DayNumber - due.DayNumber);
            return $"Overdue {days} day(s)";
        }

        if (invoice.DueDate is DateOnly dueDate && dueDate > invoice.InvoiceDate)
        {
            return $"Due {dueDate:MMM d}";
        }

        return "Pay now";
    }

    private static string DiscountPercent(InvoiceDetailView invoice)
    {
        var subtotal = invoice.LaborSubtotal + invoice.PartsSubtotal;

        if (subtotal <= 0m || invoice.DiscountAmount <= 0m)
        {
            return "0";
        }

        return Math.Round(invoice.DiscountAmount / subtotal * 100m, 2).ToString("0.##");
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, h:mm tt");
    }
}
