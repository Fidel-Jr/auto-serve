using System.Globalization;
using AutoServe.Entities.Service;
using AutoServe.Services.Catalog;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Services module, coordinating between the Blazor views and service catalog.
/// </summary>
public sealed class ServicesController
{
    private readonly IServiceCatalogService _serviceCatalog;

    public ServicesController(IServiceCatalogService serviceCatalog)
    {
        _serviceCatalog = serviceCatalog;
    }

    public Task<ServiceCatalogStats> GetStatsAsync() =>
        _serviceCatalog.GetStatsAsync();

    public Task<IReadOnlyList<ServiceCategory>> GetCategoriesAsync() =>
        _serviceCatalog.GetCategoriesAsync();

    public Task<ServicePage> GetPageAsync(ServiceListFilter filter) =>
        _serviceCatalog.GetPageAsync(filter);

    public Task<Service?> GetAsync(int id) =>
        _serviceCatalog.GetAsync(id);

    public Task<string> PeekNextServiceCodeAsync() =>
        _serviceCatalog.PeekNextServiceCodeAsync();

    public Task<Service> CreateAsync(Service service, int branchId) =>
        _serviceCatalog.CreateAsync(service, branchId);

    public Task UpdateAsync(int id, Service service) =>
        _serviceCatalog.UpdateAsync(id, service);

    public Task<ServiceCategory> CreateCategoryAsync(string name) =>
        _serviceCatalog.CreateCategoryAsync(name);

    public Task<ServiceCategory> RenameCategoryAsync(int id, string name) =>
        _serviceCatalog.RenameCategoryAsync(id, name);

    public List<string> ValidateService(
        int? categoryId,
        string name,
        string standardHoursRaw,
        string laborRateRaw)
    {
        var results = new List<string>();

        if (categoryId is null or <= 0)
        {
            results.Add("Select a category.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            results.Add("Service name is required.");
        }

        if (!TryParseDecimal(standardHoursRaw, out var hours) || hours < 0.01m || hours > 99.99m)
        {
            results.Add("Standard hours must be a number between 0.01 and 99.99.");
        }

        if (!TryParseDecimal(laborRateRaw, out var rate) || rate <= 0 || rate > 99_999_999.99m)
        {
            results.Add("Labor rate per hour must be greater than 0.");
        }

        return results;
    }

    public static bool TryParseDecimal(string? raw, out decimal value)
    {
        var text = raw?.Trim();

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
            || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value);
    }
}
