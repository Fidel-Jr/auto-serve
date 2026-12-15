using AutoServe.Entities.Branch;
using AutoServe.Services.Branches;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class BranchForm
{
    [Parameter] public int? Id { get; set; }

    private bool IsEdit => Id is > 0;
    private bool hasAccess;
    private bool isLoading;
    private bool isSaving;
    private string? errorMessage;

    private string code = string.Empty;
    private string name = string.Empty;
    private string contactNumber = string.Empty;
    private string address = string.Empty;
    private decimal stockAdjustmentThreshold = 5000m;
    private BranchStatus status = BranchStatus.Active;

    protected override async Task OnParametersSetAsync()
    {
        hasAccess = IsEdit
            ? CurrentUser.HasPermission(Permissions.BranchesEdit)
            : CurrentUser.HasPermission(Permissions.BranchesCreate);

        if (!hasAccess)
        {
            return;
        }

        if (!IsEdit)
        {
            return;
        }

        isLoading = true;
        errorMessage = null;

        try
        {
            var branch = await Controller.GetBranchByIdAsync(Id!.Value);
            if (branch is null)
            {
                errorMessage = "Branch not found.";
                return;
            }

            code = branch.BranchCode;
            name = branch.Name;
            contactNumber = branch.ContactNumber;
            address = branch.Address;
            stockAdjustmentThreshold = branch.StockAdjustmentThreshold;
            status = branch.Status;
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        isSaving = true;
        errorMessage = null;

        try
        {
            if (IsEdit)
            {
                await Controller.UpdateBranchAsync(new UpdateBranchRequest(
                    Id!.Value,
                    name,
                    address,
                    contactNumber,
                    stockAdjustmentThreshold,
                    status));
            }
            else
            {
                await Controller.CreateBranchAsync(new CreateBranchRequest(
                    code,
                    name,
                    address,
                    contactNumber,
                    stockAdjustmentThreshold,
                    status));
            }

            Navigation.NavigateTo("/branches");
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }
}
