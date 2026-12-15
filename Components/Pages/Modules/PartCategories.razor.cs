using Microsoft.AspNetCore.Components;

namespace AutoServe.Components.Pages.Modules;

public partial class PartCategories
{
    [Parameter]
    public int? Id { get; set; }

    private string name = string.Empty;
    private string description = string.Empty;
    private bool isLoading;
    private bool isSaving;
    private string? errorMessage;

    private bool IsEdit => Id.HasValue;

    protected override async Task OnInitializedAsync()
    {
        if (!IsEdit)
        {
            return;
        }

        isLoading = true;

        try
        {
            var category = await Controller.GetCategoryAsync(Id!.Value);

            if (category is null)
            {
                errorMessage = "That part category could not be found. It may have been removed.";
                return;
            }

            name = category.Name;
            description = category.Description ?? string.Empty;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "The part category could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private void Cancel()
    {
        Navigation.NavigateTo("/part-categories");
    }

    private async Task SaveAsync()
    {
        errorMessage = Controller.ValidateCategory(name, description);
        if (errorMessage is not null)
        {
            return;
        }

        var trimmedName = name.Trim();
        var trimmedDescription = description.Trim();

        isSaving = true;

        try
        {
            if (IsEdit)
            {
                await Controller.UpdateCategoryAsync(Id!.Value, trimmedName, trimmedDescription);
            }
            else
            {
                await Controller.CreateCategoryAsync(trimmedName, trimmedDescription);
            }

            Navigation.NavigateTo("/part-categories");
        }
        catch (InvalidOperationException exception)
        {
            errorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = IsEdit
                ? "The part category could not be saved. Please try again."
                : "The part category could not be added. Please try again.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
