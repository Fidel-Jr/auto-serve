using System.Globalization;
using AutoServe.Entities.Service;
using AutoServe.Services.Catalog;

namespace AutoServe.Components.Pages.Modules;

public partial class ServicesList
{
    private const int PageSize = 8;

    private ServiceCatalogStats stats = new(0, 0, 0);
    private ServicePage? result;
    private IReadOnlyList<ServiceCategory> categories = Array.Empty<ServiceCategory>();
    private string search = string.Empty;
    private string categoryFilter = string.Empty;
    private string statusFilter = string.Empty;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

    private bool isCategoryPanelOpen;
    private List<CategoryDraft> categoryDrafts = new();
    private string newCategoryName = string.Empty;
    private string? categoryError;
    private string? categoryMessage;

    private int StartItem => result is null || result.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int EndItem => result is null
        ? 0
        : Math.Min(page * PageSize, result.TotalCount);

    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            stats = await Controller.GetStatsAsync();
            categories = await Controller.GetCategoriesAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        await LoadAsync();
    }

    private async Task ChangePageAsync(int delta)
    {
        var target = page + delta;

        if (target < 1 || target > TotalPages)
        {
            return;
        }

        page = target;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var version = ++loadVersion;

        isLoading = true;
        errorMessage = null;

        try
        {
            var filter = new ServiceListFilter(
                search,
                int.TryParse(categoryFilter, out var categoryId) && categoryId > 0 ? categoryId : null,
                ParseStatus(statusFilter),
                page,
                PageSize);

            var loaded = await Controller.GetPageAsync(filter);

            if (version != loadVersion)
            {
                return;
            }

            result = loaded;
        }
        catch (Exception exception)
        {
            if (version != loadVersion)
            {
                return;
            }

            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Services could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private async Task OpenCategoriesAsync()
    {
        categoryError = null;
        categoryMessage = null;
        newCategoryName = string.Empty;

        try
        {
            var loaded = await Controller.GetCategoriesAsync();
            categoryDrafts = loaded
                .Select(category => new CategoryDraft
                {
                    Id = category.Id,
                    Name = category.Name,
                    Draft = category.Name
                })
                .ToList();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            categoryDrafts = new List<CategoryDraft>();
            categoryError = "Categories could not be loaded. Please try again.";
        }

        isCategoryPanelOpen = true;
    }

    private void CloseCategories()
    {
        isCategoryPanelOpen = false;
    }

    private async Task AddCategoryAsync()
    {
        categoryError = null;
        categoryMessage = null;

        try
        {
            var created = await Controller.CreateCategoryAsync(newCategoryName);
            categoryDrafts.Add(new CategoryDraft
            {
                Id = created.Id,
                Name = created.Name,
                Draft = created.Name
            });
            categoryDrafts = categoryDrafts.OrderBy(draft => draft.Name).ToList();
            newCategoryName = string.Empty;
            categoryMessage = $"Category \"{created.Name}\" added.";
            await RefreshCategoryDataAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            categoryError = exception is InvalidOperationException
                ? exception.Message
                : "The category could not be added. Please try again.";
        }
    }

    private async Task RenameCategoryAsync(CategoryDraft draft)
    {
        categoryError = null;
        categoryMessage = null;

        try
        {
            var renamed = await Controller.RenameCategoryAsync(draft.Id, draft.Draft);
            draft.Name = renamed.Name;
            draft.Draft = renamed.Name;
            categoryMessage = $"Saved as \"{renamed.Name}\".";
            await RefreshCategoryDataAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            categoryError = exception is InvalidOperationException
                ? exception.Message
                : "The category could not be saved. Please try again.";
        }
    }

    private async Task RefreshCategoryDataAsync()
    {
        try
        {
            categories = await Controller.GetCategoriesAsync();
            stats = await Controller.GetStatsAsync();
            await LoadAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    private static ServiceStatus? ParseStatus(string? value) =>
        Enum.TryParse<ServiceStatus>(value, ignoreCase: true, out var parsed) ? parsed : null;

    private static string Hours(decimal value) =>
        value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Peso(decimal value) =>
        "₱" + value.ToString("N2", CultureInfo.InvariantCulture);

    private sealed class CategoryDraft
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Draft { get; set; } = string.Empty;
    }
}
