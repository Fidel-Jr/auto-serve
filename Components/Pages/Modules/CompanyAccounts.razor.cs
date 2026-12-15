using AutoServe.Services.Customers;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class CompanyAccounts
{
    private const int PageSize = 15;

    private CompanyAccountPage? result;
    private IReadOnlyList<CompanyAccountRow> items => result?.Items ?? Array.Empty<CompanyAccountRow>();
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private bool showOverdueOnly;
    private bool canViewAllBranches;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

    private IReadOnlyList<CustomerBranchOption> branches = Array.Empty<CustomerBranchOption>();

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
        canViewAllBranches = CurrentUser.HasPermission(Permissions.BranchesViewAll);

        await LoadBranchesAsync();
        await LoadAsync();
    }

    private async Task LoadBranchesAsync()
    {
        if (!canViewAllBranches)
        {
            return;
        }

        try
        {
            branches = await Controller.GetBranchesAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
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
            int? selectedBranchId = int.TryParse(branchFilter, out var parsedBranchId)
                ? parsedBranchId
                : null;

            var filter = new CompanyAccountFilter(
                selectedBranchId,
                search,
                showOverdueOnly,
                page,
                PageSize);

            var loaded = await Controller.GetCompanyAccountsAsync(filter);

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
            errorMessage = "Company accounts could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
