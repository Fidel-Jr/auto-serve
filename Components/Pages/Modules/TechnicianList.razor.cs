using AutoServe.Entities.Technician;
using AutoServe.Services.Technicians;

namespace AutoServe.Components.Pages.Modules;

public partial class TechnicianList
{
    [Microsoft.AspNetCore.Components.Inject]
    private AutoServe.Services.Auth.ICurrentUser CurrentUser { get; set; } = default!;
    private const int PageSize = 10;

    private TechnicianListStats stats = new(0, 0, 0, 0);
    private TechnicianPage? result;
    private IReadOnlyList<BranchOption> branches = Array.Empty<BranchOption>();
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private string statusFilter = string.Empty;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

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
            branches = await Controller.GetBranchOptionsAsync();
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
            var selectedBranchId = string.Equals(CurrentUser.RoleName, AutoServe.Services.Auth.RoleNames.Administrator, StringComparison.OrdinalIgnoreCase)
                ? (int.TryParse(branchFilter, out var branchId) ? branchId : (int?)null)
                : CurrentUser.BranchId;

            var filter = new TechnicianListFilter(
                search,
                ParseEnum<TechnicianStatus>(statusFilter),
                selectedBranchId,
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
            errorMessage = "Technicians could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : null;

    private static string StatusText(TechnicianStatus status) => status switch
    {
        TechnicianStatus.Active => "Available",
        TechnicianStatus.OnLeave => "On leave",
        _ => "Inactive"
    };

    private static string Specialization(Technician technician) =>
        string.IsNullOrWhiteSpace(technician.Specialization)
            ? "General mechanic"
            : technician.Specialization;

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string FormatDate(DateOnly value) =>
        value.Year < 1900 ? "—" : value.ToString("MMM d, yyyy");
}