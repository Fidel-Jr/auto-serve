using AutoServe.Services.Parts;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class PurchaseRequestPreview
{
    [SupplyParameterFromQuery(Name = "partId")]
    public int? PartId { get; set; }

    [SupplyParameterFromQuery(Name = "repairOrderPartId")]
    public int? RepairOrderPartId { get; set; }

    [SupplyParameterFromQuery(Name = "quantity")]
    public int? NeededQuantity { get; set; }

    private PurchaseOrderFormContext? form;
    private bool isLoading = true;
    private bool isSaving;
    private string? errorMessage;

    private int selectedSupplierId;
    private int selectedPartId;
    private int selectedLineId;
    private int quantity = 1;
    private decimal unitCost;
    private DateTime? expectedDate;
    private string notes = string.Empty;

    private PurchaseOrderPartOption? SelectedPart =>
        form?.Parts.FirstOrDefault(part => part.Id == selectedPartId);

    private PurchaseOrderRepairOrderLineOption? SelectedLine =>
        form?.RepairOrderLines.FirstOrDefault(line => line.RepairOrderPartId == selectedLineId);

    private decimal TotalCost => quantity > 0 && unitCost > 0 ? quantity * unitCost : 0m;

    private bool CanSubmit =>
        !isSaving &&
        form is not null &&
        selectedSupplierId > 0 &&
        selectedPartId > 0 &&
        quantity > 0 &&
        unitCost >= 0;

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            form = await Controller.GetPurchaseOrderFormContextAsync();
            ApplyInitialSelection();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception is UnauthorizedAccessException
                ? exception.Message
                : "The purchase request form could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private void ApplyInitialSelection()
    {
        if (form is null)
        {
            return;
        }

        if (RepairOrderPartId is > 0)
        {
            selectedLineId = RepairOrderPartId.Value;
        }

        if (PartId is > 0)
        {
            selectedPartId = PartId.Value;
        }

        OnLineChanged();
        OnPartChanged();

        if (selectedLineId > 0 && SelectedLine is { } line)
        {
            if (selectedPartId <= 0)
            {
                selectedPartId = line.PartId;
            }

            if (NeededQuantity is > 0)
            {
                quantity = NeededQuantity.Value;
            }
            else
            {
                quantity = Math.Max(1, line.QuantityRemaining);
            }
        }
        else if (NeededQuantity is > 0)
        {
            quantity = NeededQuantity.Value;
        }

        if (selectedSupplierId <= 0 && SelectedPart?.SupplierId is int supplierId)
        {
            selectedSupplierId = supplierId;
        }

        if (selectedSupplierId <= 0 && form.Suppliers.Count > 0)
        {
            selectedSupplierId = form.Suppliers[0].Id;
        }

        if (unitCost <= 0 && SelectedPart is { } part)
        {
            unitCost = part.CostPrice;
        }
    }

    private void OnLineChanged()
    {
        if (SelectedLine is not { } line)
        {
            return;
        }

        selectedPartId = line.PartId;
        quantity = Math.Max(1, line.QuantityRemaining);
        OnPartChanged();
    }

    private void OnPartChanged()
    {
        if (SelectedPart is not { } part)
        {
            return;
        }

        unitCost = part.CostPrice;

        if (part.SupplierId is int supplierId &&
            form?.Suppliers.Any(supplier => supplier.Id == supplierId) == true)
        {
            selectedSupplierId = supplierId;
        }
    }

    private async Task SubmitAsync()
    {
        if (!CanSubmit || isSaving)
        {
            return;
        }

        isSaving = true;
        errorMessage = null;

        try
        {
            var id = await Controller.CreatePurchaseOrderAsync(new PurchaseOrderCreateRequest(
                selectedSupplierId,
                selectedPartId,
                selectedLineId > 0 ? selectedLineId : null,
                quantity,
                unitCost,
                expectedDate,
                notes));

            Navigation.NavigateTo($"/purchase-orders/{id}");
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
}
