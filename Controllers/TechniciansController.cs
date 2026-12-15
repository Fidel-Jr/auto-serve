using AutoServe.Entities.Technician;
using AutoServe.Services.Technicians;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Technicians module, coordinating between the Blazor views and technician services.
/// </summary>
public sealed class TechniciansController
{
    private readonly ITechnicianService _technicianService;

    public TechniciansController(ITechnicianService technicianService)
    {
        _technicianService = technicianService;
    }

    public Task<TechnicianListStats> GetStatsAsync() =>
        _technicianService.GetStatsAsync();

    public Task<IReadOnlyList<BranchOption>> GetBranchOptionsAsync() =>
        _technicianService.GetBranchOptionsAsync();

    public Task<TechnicianPage> GetPageAsync(TechnicianListFilter filter) =>
        _technicianService.GetPageAsync(filter);

    public Task<Technician?> GetByIdAsync(int id) =>
        _technicianService.GetByIdAsync(id);

    public Task<string> PeekNextTechnicianNumberAsync() =>
        _technicianService.PeekNextTechnicianNumberAsync();

    public Task<Technician> CreateAsync(Technician technician, int branchId) =>
        _technicianService.CreateAsync(technician, branchId);

    public Task<Technician> UpdateAsync(int id, Technician technician) =>
        _technicianService.UpdateAsync(id, technician);

    public List<string> ValidateTechnician(
        string firstName,
        string lastName,
        int branchId,
        string dateHired)
    {
        var results = new List<string>();

        if (string.IsNullOrWhiteSpace(firstName))
        {
            results.Add("First name is required.");
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            results.Add("Last name is required.");
        }

        if (branchId <= 0)
        {
            results.Add("Branch is required.");
        }

        if (!string.IsNullOrWhiteSpace(dateHired) &&
            (!DateOnly.TryParse(dateHired, out var parsed) || parsed > DateOnly.FromDateTime(DateTime.Today)))
        {
            results.Add("Date hired must be a valid date that is not in the future.");
        }

        return results;
    }
}
