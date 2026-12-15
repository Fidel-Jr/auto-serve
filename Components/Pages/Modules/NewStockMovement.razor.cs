using AutoServe.Services.Parts;

namespace AutoServe.Components.Pages.Modules;

public partial class NewStockMovement
{
    private StockMovementFormContext? formContext;
    private bool isLoading = true;
    private string? loadError;

    private MovementType formType = MovementType.StockIn;
    private int formPartId;
    private int formReturnLineId;
    private int formQuantity = 1;
    private decimal? formUnitCost;
    private string formReason = string.Empty;
    private bool formIncrease = true;
    private bool isSaving;
    private string? formError;

    private StockReturnLineOption? SelectedReturnLine =>
        formContext?.ReturnLines.FirstOrDefault(line => line.RepairOrderPartId == formReturnLineId);

    private StockMovementPartOption? SelectedPart
    {
        get
        {
            if (formContext is null)
            {
                return null;
            }

            var partId = formType == MovementType.Return
                ? SelectedReturnLine?.PartId ?? 0
                : formPartId;

            return formContext.Parts.FirstOrDefault(part => part.Id == partId);
        }
    }

    private int CurrentStock => SelectedPart?.QuantityOnHand ?? 0;

    private int SignedQuantity => formQuantity <= 0
        ? 0
        : formType switch
        {
            MovementType.StockIn or MovementType.Return => formQuantity,
            MovementType.Damage => -formQuantity,
            MovementType.Adjustment => formIncrease ? formQuantity : -formQuantity,
            _ => 0
        };

    private int StockAfter => CurrentStock + SignedQuantity;

    private bool ReasonRequired =>
        formType is MovementType.StockIn or MovementType.Damage or MovementType.Adjustment;

    private decimal EffectiveUnitCost => formType == MovementType.StockIn
        ? formUnitCost is > 0 ? formUnitCost.Value : SelectedPart?.CostPrice ?? 0m
        : SelectedPart?.CostPrice ?? 0m;

    private bool WillNeedApproval =>
        formContext is not null &&
        SelectedPart is not null &&
        (formType == MovementType.Damage || formType == MovementType.Adjustment) &&
        Math.Abs(SignedQuantity) * EffectiveUnitCost > formContext.StockAdjustmentThreshold;

    private bool CanSubmit =>
        !isSaving &&
        SelectedPart is not null &&
        formQuantity > 0 &&
        StockAfter >= 0 &&
        (!ReasonRequired || !string.IsNullOrWhiteSpace(formReason)) &&
        (formType != MovementType.Return || SelectedReturnLine is not null);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            formContext = await Controller.GetStockMovementFormContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            loadError = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void SelectType(MovementType type)
    {
        if (formType == type)
        {
            return;
        }

        formType = type;
        formPartId = 0;
        formReturnLineId = 0;
        formQuantity = 1;
        formUnitCost = null;
        formReason = string.Empty;
        formIncrease = true;
        formError = null;
    }

    private void OnPartChanged()
    {
        formUnitCost = SelectedPart?.CostPrice;
        formError = null;
    }

    private void OnReturnLineChanged()
    {
        formUnitCost = SelectedPart?.CostPrice;
        formQuantity = SelectedReturnLine is null ? 1 : Math.Max(1, SelectedReturnLine.QuantityRemaining);
        formError = null;
    }

    private async Task SubmitMovementAsync()
    {
        if (!CanSubmit || SelectedPart is null || isSaving)
        {
            return;
        }

        isSaving = true;
        formError = null;

        try
        {
            var result = await Controller.PostStockMovementAsync(new PostStockMovementRequest(
                formType,
                SelectedPart.Id,
                formQuantity,
                formType == MovementType.StockIn ? formUnitCost : null,
                formReason,
                formIncrease,
                formType == MovementType.Return ? formReturnLineId : null));

            var message = result.RequiresApproval
                ? "Waiting for Branch Manager approval. The movement has not been posted yet."
                : $"Recorded {StockMovementText.MovementTypeLabel((int)formType)} movement for {SelectedPart.PartNo}.";
            var tab = result.RequiresApproval ? "pending" : "history";

            Navigation.NavigateTo(
                $"/stock-movements?tab={tab}&notice={Uri.EscapeDataString(message)}");
        }
        catch (Exception exception)
        {
            formError = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
