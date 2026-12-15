using AutoServe.Entities.Branch;
using AutoServe.Services.Branches;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class Branches
{
    private IReadOnlyList<BranchListRow> branches = Array.Empty<BranchListRow>();
    private string search = string.Empty;
    private string statusFilter = string.Empty;
    private bool isLoading = true;
    private string? errorMessage;
    private bool canCreate;
    private bool canEdit;

    protected override async Task OnInitializedAsync()
    {
        canCreate = CurrentUser.HasPermission(Permissions.BranchesCreate);
        canEdit = CurrentUser.HasPermission(Permissions.BranchesEdit);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            BranchStatus? parsedStatus = Enum.TryParse<BranchStatus>(statusFilter, out var s) ? s : null;
            branches = await Controller.GetBranchesAsync(search, parsedStatus);
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
