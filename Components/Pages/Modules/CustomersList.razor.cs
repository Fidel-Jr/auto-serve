using AutoServe.Entities.Customer;
using AutoServe.Services.Auth;
using Permissions = AutoServe.Services.Auth.Permissions;
using AutoServe.Services.Customers;

namespace AutoServe.Components.Pages.Modules;

public partial class CustomersList
{
    private const int PageSize = 10;

    private CustomerListStats stats = new(0, 0, 0, 0);
    private CustomerPage? result;
    private string search = string.Empty;
    private string customerTypeFilter = string.Empty;
    private string paymentTermFilter = string.Empty;
    private string statusFilter = string.Empty;
    private string branchFilter = string.Empty;
    private bool canSelectBranch;
    private bool canCreateCustomer;
    private bool canEditCustomer;
    private IReadOnlyList<CustomerBranchOption> branches = Array.Empty<CustomerBranchOption>();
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
        canSelectBranch = CurrentUser.HasPermission(Permissions.BranchesViewAll);
        canCreateCustomer = CurrentUser.HasPermission(Permissions.CustomersCreate);
        canEditCustomer = CurrentUser.HasPermission(Permissions.CustomersEdit);

        // Stay in the loading state until the first page of results is in, so the
        // empty-state message never shows while the initial fetch is still running.
        try
        {
            stats = await Controller.GetStatsAsync();
            if (canSelectBranch)
            {
                branches = await Controller.GetBranchesAsync();
            }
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
            var filter = new CustomerListFilter(
                search,
                ParseEnum<CustomerType>(customerTypeFilter),
                ParseEnum<PaymentTerms>(paymentTermFilter),
                ParseEnum<CustomerStatus>(statusFilter),
                page,
                PageSize,
                int.TryParse(branchFilter, out var branchId) ? branchId : null);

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
            errorMessage = "Customers could not be loaded. Please try again.";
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

    private static string SecondaryLine(CustomerListRow row)
    {
        var customer = row.Customer;

        if (customer.CustomerType == CustomerType.Company)
        {
            return string.IsNullOrWhiteSpace(row.PrimaryContactName)
                ? "No contact person"
                : $"Contact: {row.PrimaryContactName}";
        }

        return string.IsNullOrWhiteSpace(customer.Email) ? "No email" : customer.Email;
    }

    private static string PaymentTermText(PaymentTerms paymentTerm) => paymentTerm switch
    {
        PaymentTerms.CompanyAccount => "Company account",
        _ => "Pays after service"
    };
}
