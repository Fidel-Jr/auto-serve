using AutoServe.Entities.Part;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class Suppliers
{
    [Parameter] public int? Id { get; set; }

    private string name = string.Empty;
    private string contactPerson = string.Empty;
    private string contactNumber = string.Empty;
    private string email = string.Empty;
    private string address = string.Empty;
    private SupplierStatus status = SupplierStatus.Active;

    private bool isLoading;
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();

    private bool IsEdit => Id is > 0;

    protected override async Task OnInitializedAsync()
    {
        if (!IsEdit)
        {
            return;
        }

        isLoading = true;

        try
        {
            var supplier = await Controller.GetSupplierAsync(Id!.Value);

            if (supplier is null)
            {
                errorMessage = "That supplier could not be found. It may have been removed.";
                return;
            }

            name = supplier.Name;
            contactPerson = supplier.ContactPerson ?? string.Empty;
            contactNumber = supplier.ContactNumber ?? string.Empty;
            email = supplier.Email ?? string.Empty;
            address = supplier.Address ?? string.Empty;
            status = Enum.IsDefined(typeof(SupplierStatus), supplier.Status)
                ? supplier.Status
                : SupplierStatus.Active;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The supplier could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private void Cancel()
    {
        Navigation.NavigateTo("/suppliers");
    }

    private async Task SaveAsync()
    {
        if (isSaving || isLoading)
        {
            return;
        }

        errorMessage = null;
        errors = Controller.ValidateSupplier(name, contactPerson, contactNumber, email, address);

        if (errors.Count > 0)
        {
            return;
        }

        isSaving = true;

        try
        {
            var supplier = new Supplier
            {
                Name = name.Trim(),
                ContactPerson = contactPerson.Trim(),
                ContactNumber = contactNumber.Trim(),
                Email = email.Trim(),
                Address = address.Trim(),
                Status = status
            };

            if (IsEdit)
            {
                await Controller.UpdateSupplierAsync(Id!.Value, supplier);
            }
            else
            {
                await Controller.CreateSupplierAsync(supplier);
            }

            Navigation.NavigateTo("/suppliers");
        }
        catch (InvalidOperationException exception)
        {
            errorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The supplier could not be saved. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
