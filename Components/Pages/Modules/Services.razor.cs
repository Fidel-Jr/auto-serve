using System.Globalization;
using AutoServe.Controllers;
using AutoServe.Entities.Service;
using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class Services
{
    [Parameter] public int? Id { get; set; }

    private IReadOnlyList<ServiceCategory> categories = Array.Empty<ServiceCategory>();
    private int? categoryId;
    private string name = string.Empty;
    private string description = string.Empty;
    private string standardHoursRaw = string.Empty;
    private string laborRateRaw = string.Empty;
    private ServiceStatus status = ServiceStatus.Active;

    private int branchId;
    private string serviceNumberPreview = "—";
    private bool isSaving;
    private string? errorMessage;
    private IReadOnlyList<string> errors = Array.Empty<string>();
    private string? successMessage;

    private bool IsEdit => Id is > 0;

    private decimal? StandardHours => ServicesController.TryParseDecimal(standardHoursRaw, out var value) ? value : null;

    private decimal? LaborRate => ServicesController.TryParseDecimal(laborRateRaw, out var value) ? value : null;

    private decimal? StandardLabor =>
        StandardHours is { } hours && LaborRate is { } rate ? hours * rate : null;

    private string CategoryName =>
        categories.FirstOrDefault(category => category.Id == categoryId)?.Name ?? "—";

    protected override async Task OnInitializedAsync()
    {
        var authState = await AuthStateProvider.GetAuthenticationStateAsync();
        _ = int.TryParse(authState.User.FindFirst("branch_id")?.Value, out branchId);

        try
        {
            categories = await Controller.GetCategoriesAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Categories could not be loaded. Please try again.";
        }

        if (IsEdit)
        {
            await LoadServiceAsync();
            return;
        }

        await RefreshPreviewAsync();
    }

    private async Task LoadServiceAsync()
    {
        errorMessage = null;

        try
        {
            var service = await Controller.GetAsync(Id!.Value);

            if (service is null)
            {
                errorMessage = "That service could not be found. It may have been removed.";
                return;
            }

            serviceNumberPreview = service.ServiceCode;
            categoryId = service.CategoryId;
            name = service.Name;
            description = service.Description;
            standardHoursRaw = service.StandardHours.ToString("0.0", CultureInfo.InvariantCulture);
            laborRateRaw = service.LaborRate.ToString("0.00", CultureInfo.InvariantCulture);
            status = service.Status == ServiceStatus.Inactive
                ? ServiceStatus.Inactive
                : ServiceStatus.Active;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The service could not be loaded. Please try again.";
        }
    }

    private async Task RefreshPreviewAsync()
    {
        if (branchId <= 0)
        {
            serviceNumberPreview = "—";
            return;
        }

        try
        {
            serviceNumberPreview = await Controller.PeekNextServiceCodeAsync();
        }
        catch
        {
            serviceNumberPreview = "—";
        }
    }

    private void Cancel()
    {
        successMessage = null;
        Navigation.NavigateTo("/services");
    }

    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        errorMessage = null;
        successMessage = null;
        errors = Controller.ValidateService(categoryId, name, standardHoursRaw, laborRateRaw);

        if (errors.Count > 0)
        {
            return;
        }

        if (!IsEdit && branchId <= 0)
        {
            errorMessage = "Cannot determine your branch. Sign in again and retry.";
            return;
        }

        isSaving = true;

        try
        {
            ServicesController.TryParseDecimal(standardHoursRaw, out var hours);
            ServicesController.TryParseDecimal(laborRateRaw, out var rate);

            var service = new Service
            {
                CategoryId = categoryId!.Value,
                Name = name.Trim(),
                Description = description.Trim(),
                StandardHours = hours,
                LaborRate = rate,
                Status = status
            };

            if (IsEdit)
            {
                await Controller.UpdateAsync(Id!.Value, service);
                Navigation.NavigateTo("/services");
                return;
            }

            var created = await Controller.CreateAsync(service, branchId);

            successMessage = $"Service {created.ServiceCode} ({created.Name}) saved.";

            ResetForm();
            await RefreshPreviewAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The service could not be saved. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Peso(decimal value) =>
        "₱" + value.ToString("N2", CultureInfo.InvariantCulture);

    private void ResetForm()
    {
        categoryId = null;
        name = string.Empty;
        description = string.Empty;
        standardHoursRaw = string.Empty;
        laborRateRaw = string.Empty;
        status = ServiceStatus.Active;
        errors = Array.Empty<string>();
        errorMessage = null;
    }
}
