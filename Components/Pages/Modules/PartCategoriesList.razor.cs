using AutoServe.Services.Parts;

namespace AutoServe.Components.Pages.Modules;

public partial class PartCategoriesList
{
    private IReadOnlyList<PartCategoryRow> allCategories = Array.Empty<PartCategoryRow>();
    private IReadOnlyList<PartCategoryRow> categories = Array.Empty<PartCategoryRow>();
    private string search = string.Empty;
    private bool isLoading = true;
    private string? errorMessage;

    private int TotalCategories => allCategories.Count;
    private int CategoriesInUse => allCategories.Count(category => category.PartCount > 0);
    private int EmptyCategories => allCategories.Count(category => category.PartCount == 0);
    private int PartsCategorized => allCategories.Sum(category => category.PartCount);

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            allCategories = await Controller.GetCategoryRecordsAsync();
            ApplyFilter();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Part categories could not be loaded. Please try again.";
            allCategories = Array.Empty<PartCategoryRow>();
            categories = Array.Empty<PartCategoryRow>();
        }
        finally
        {
            isLoading = false;
        }
    }

    private void ApplyFilter()
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            categories = allCategories;
            return;
        }

        var term = search.Trim();

        categories = allCategories
            .Where(category =>
                category.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                category.Description.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
