using AutoServe.Entities.Auth;
using AutoServe.Services.Auth;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class AdminUsers
{
    private AdminUsersContext? context;
    private IReadOnlyList<AdminUserRow> users = Array.Empty<AdminUserRow>();
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private string roleFilter = string.Empty;
    private string statusFilter = string.Empty;
    private bool isLoading = true;
    private string? errorMessage;
    private string? successMessage;
    private bool canCreate;
    private bool canEdit;
    private bool canResetPassword;

    private bool showUserModal;
    private int? editingUserId;
    private string formUsername = string.Empty;
    private string formPassword = string.Empty;
    private string formFullName = string.Empty;
    private string formContact = string.Empty;
    private int formBranchId;
    private int formRoleId;
    private UserStatus formStatus = UserStatus.Active;

    private AdminUserRow? resetUser;
    private string newPassword = string.Empty;
    private bool isSaving;
    private string? modalError;

    protected override async Task OnInitializedAsync()
    {
        canCreate = CurrentUser.HasPermission(Permissions.UsersCreate);
        canEdit = CurrentUser.HasPermission(Permissions.UsersEdit);
        canResetPassword = CurrentUser.HasPermission(Permissions.UsersResetPassword);

        try
        {
            context = await Controller.GetUsersContextAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }

        await LoadUsersAsync();
    }

    private async Task LoadUsersAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            int? bId = int.TryParse(branchFilter, out var b) ? b : null;
            int? rId = int.TryParse(roleFilter, out var r) ? r : null;
            UserStatus? st = Enum.TryParse<UserStatus>(statusFilter, out var s) ? s : null;
            users = await Controller.GetUsersAsync(bId, rId, st, search);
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

    private void OpenCreate()
    {
        editingUserId = null;
        formUsername = string.Empty;
        formPassword = string.Empty;
        formFullName = string.Empty;
        formContact = string.Empty;
        formBranchId = context?.Branches.FirstOrDefault()?.Id ?? 0;
        formRoleId = context?.Roles.FirstOrDefault()?.Id ?? 0;
        formStatus = UserStatus.Active;
        modalError = null;
        showUserModal = true;
    }

    private void OpenEdit(AdminUserRow user)
    {
        editingUserId = user.Id;
        formUsername = user.Username;
        formPassword = string.Empty;
        formFullName = user.FullName;
        formContact = user.ContactNumber ?? string.Empty;
        formBranchId = user.BranchId;
        formRoleId = user.RoleId;
        formStatus = user.Status;
        modalError = null;
        showUserModal = true;
    }

    private void CloseUserModal()
    {
        if (!isSaving) showUserModal = false;
    }

    private async Task SaveUserAsync()
    {
        if (isSaving) return;

        if (formBranchId <= 0 && context?.Branches.Count > 0)
        {
            formBranchId = context.Branches[0].Id;
        }

        if (formRoleId <= 0 && context?.Roles.Count > 0)
        {
            formRoleId = context.Roles[0].Id;
        }

        isSaving = true;
        modalError = null;
        successMessage = null;

        try
        {
            if (editingUserId is null)
            {
                await Controller.CreateUserAsync(new CreateAdminUserRequest(
                    formUsername, formPassword, formFullName, formContact, formBranchId, formRoleId, formStatus));
                successMessage = $"User {formUsername} created.";
            }
            else
            {
                await Controller.UpdateUserAsync(new UpdateAdminUserRequest(
                    editingUserId.Value, formFullName, formContact, formBranchId, formRoleId, formStatus));
                successMessage = $"User {formUsername} updated.";
            }

            showUserModal = false;
            await LoadUsersAsync();
        }
        catch (Exception exception)
        {
            modalError = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private void OpenResetPassword(AdminUserRow user)
    {
        resetUser = user;
        newPassword = string.Empty;
        modalError = null;
    }

    private void CloseResetModal()
    {
        if (!isSaving) resetUser = null;
    }

    private async Task SaveResetPasswordAsync()
    {
        if (resetUser is null || isSaving) return;
        isSaving = true;
        modalError = null;
        successMessage = null;

        try
        {
            await Controller.ResetPasswordAsync(resetUser.Id, newPassword);
            successMessage = $"Password reset for {resetUser.Username}.";
            resetUser = null;
        }
        catch (Exception exception)
        {
            modalError = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private static string Initials(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "U";
        }

        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2
            ? string.Concat(parts[0][0], parts[^1][0]).ToUpperInvariant()
            : fullName[..Math.Min(2, fullName.Length)].ToUpperInvariant();
    }
}
