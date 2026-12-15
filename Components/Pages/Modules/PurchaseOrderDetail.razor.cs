using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class PurchaseOrderDetail
{
    [Parameter]
    public int Id { get; set; }

    private PurchaseOrderDetailView? order;
    private bool isLoading = true;
    private bool isSaving;
    private string? errorMessage;
    private string? successMessage;
    private string approveRemarks = string.Empty;
    private bool showReject;
    private string rejectReason = string.Empty;
    private List<ReceiveLine> receiveLines = new();

    private bool CanReceive => receiveLines.Any(line => line.Quantity > 0);

    protected override async Task OnParametersSetAsync() => await LoadAsync();

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            order = await Controller.GetPurchaseOrderDetailAsync(Id);

            if (order is not null)
            {
                receiveLines = order.Items
                    .Where(item => item.QuantityRemaining > 0)
                    .Select(item => new ReceiveLine
                    {
                        ItemId = item.Id,
                        Description = item.Description,
                        Remaining = item.QuantityRemaining
                    })
                    .ToList();
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception is UnauthorizedAccessException
                ? exception.Message
                : "The purchase order could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task ApproveAsync()
    {
        if (order is null || isSaving)
        {
            return;
        }

        await RunActionAsync(
            () => Controller.ApprovePurchaseOrderAsync(order.Id, approveRemarks),
            "Purchase request approved. Inventory Staff can now mark it as ordered.");
    }

    private async Task RejectAsync()
    {
        if (order is null || isSaving)
        {
            return;
        }

        await RunActionAsync(
            () => Controller.RejectPurchaseOrderAsync(order.Id, rejectReason),
            "Purchase request rejected.");
    }

    private async Task MarkOrderedAsync()
    {
        if (order is null || isSaving)
        {
            return;
        }

        await RunActionAsync(
            () => Controller.MarkPurchaseOrderOrderedAsync(order.Id),
            "Purchase order marked as ordered.");
    }

    private async Task ReceiveAsync()
    {
        if (order is null || isSaving || !CanReceive)
        {
            return;
        }

        var items = receiveLines
            .Where(line => line.Quantity > 0)
            .Select(line => new ReceivePurchaseOrderItem(line.ItemId, line.Quantity))
            .ToList();

        await RunActionAsync(
            () => Controller.ReceivePurchaseOrderAsync(order.Id, items),
            "Stock received. Linked repair-order lines now show Parts arrived.");
    }

    private async Task RunActionAsync(Func<Task> action, string message)
    {
        isSaving = true;
        errorMessage = null;
        successMessage = null;

        try
        {
            await action();
            successMessage = message;
            showReject = false;
            rejectReason = string.Empty;
            approveRemarks = string.Empty;
            await LoadAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, yyyy h:mm tt");
    }

    private sealed class ReceiveLine
    {
        public int ItemId { get; set; }
        public string Description { get; set; } = string.Empty;
        public int Remaining { get; set; }
        public int Quantity { get; set; }
    }
}
