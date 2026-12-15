using AutoServe.Services.Auth;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class AdminRoles
{
    private sealed class PermissionDraft
    {
        public int PermissionId { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Module { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public bool IsAssigned { get; set; }
        public bool RequiresOwnerApproval { get; set; }
    }

    private IReadOnlyList<AdminRoleRow> roles = Array.Empty<AdminRoleRow>();
    private AdminRoleRow? selectedRole;
    private List<PermissionDraft> permissionDrafts = new();
    private bool isLoading = true;
    private bool isSaving;
    private string? errorMessage;
    private string? successMessage;
    private bool canCreate;
    private bool canEdit;

    private bool showRoleModal;
    private int? editingRoleId;
    private bool editingRoleIsSystem;
    private string newRoleName = string.Empty;
    private string newRoleDesc = string.Empty;
    private string? modalError;

    protected override async Task OnInitializedAsync()
    {
        canCreate = CurrentUser.HasPermission(Permissions.RolesCreate);
        canEdit = CurrentUser.HasPermission(Permissions.RolesEdit);
        await LoadRolesAsync();
    }

    private async Task LoadRolesAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            roles = await Controller.GetRolesAsync();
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

    private async Task SelectRoleAsync(AdminRoleRow role)
    {
        selectedRole = role;
        successMessage = null;
        errorMessage = null;

        try
        {
            var rows = await Controller.GetRolePermissionsAsync(role.Id);
            permissionDrafts = rows.Select(r => new PermissionDraft
            {
                PermissionId = r.PermissionId,
                Code = r.Code,
                Module = r.Module,
                Description = r.Description,
                IsAssigned = r.IsAssigned,
                RequiresOwnerApproval = r.RequiresOwnerApproval
            }).ToList();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
    }

    private async Task SavePermissionsAsync()
    {
        if (selectedRole is null || isSaving) return;
        isSaving = true;
        errorMessage = null;
        successMessage = null;

        try
        {
            var assignments = permissionDrafts
                .Select(d => new RolePermissionAssignment(d.PermissionId, d.IsAssigned, d.RequiresOwnerApproval))
                .ToList();

            await Controller.SaveRolePermissionsAsync(selectedRole.Id, assignments);
            successMessage = $"Permissions updated for {selectedRole.Name}.";
            await LoadRolesAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isSaving = false;
        }
    }

    private void OpenCreateRole()
    {
        editingRoleId = null;
        editingRoleIsSystem = false;
        newRoleName = string.Empty;
        newRoleDesc = string.Empty;
        modalError = null;
        showRoleModal = true;
    }

    private void OpenEditRole(AdminRoleRow role)
    {
        editingRoleId = role.Id;
        editingRoleIsSystem = role.IsSystem;
        newRoleName = role.Name;
        newRoleDesc = role.Description;
        modalError = null;
        showRoleModal = true;
    }

    private void CloseRoleModal()
    {
        if (!isSaving) showRoleModal = false;
    }

    private async Task SaveRoleAsync()
    {
        if (isSaving) return;
        isSaving = true;
        modalError = null;

        try
        {
            if (editingRoleId is null)
            {
                await Controller.CreateRoleAsync(newRoleName, newRoleDesc);
                successMessage = $"Role '{newRoleName}' created.";
            }
            else
            {
                await Controller.UpdateRoleAsync(editingRoleId.Value, newRoleName, newRoleDesc);
                successMessage = $"Role '{newRoleName}' updated.";
            }

            showRoleModal = false;
            await LoadRolesAsync();
            if (editingRoleId is int id)
            {
                selectedRole = roles.FirstOrDefault(r => r.Id == id);
            }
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
}
