using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using AutoServe.Services.Approvals;
using AutoServe.Services.Audit;
using AutoServe.Services.Auth;
using AutoServe.Services.Branches;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for Admin Users, Roles, Branches, Approvals, and Audit Log modules.
/// </summary>
public sealed class AdminController
{
    private readonly IUserRoleAdminService _adminService;
    private readonly IBranchService _branchService;
    private readonly IApprovalsService _approvalsService;
    private readonly IAuditLogService _auditLogService;

    public AdminController(
        IUserRoleAdminService adminService,
        IBranchService branchService,
        IApprovalsService approvalsService,
        IAuditLogService auditLogService)
    {
        _adminService = adminService;
        _branchService = branchService;
        _approvalsService = approvalsService;
        _auditLogService = auditLogService;
    }

    // --- Users & Roles ---
    public Task<AdminUsersContext> GetUsersContextAsync() =>
        _adminService.GetUsersContextAsync();

    public Task<IReadOnlyList<AdminUserRow>> GetUsersAsync(int? branchId, int? roleId, UserStatus? status, string? search) =>
        _adminService.GetUsersAsync(branchId, roleId, status, search);

    public Task CreateUserAsync(CreateAdminUserRequest request) =>
        _adminService.CreateUserAsync(request);

    public Task UpdateUserAsync(UpdateAdminUserRequest request) =>
        _adminService.UpdateUserAsync(request);

    public Task ResetPasswordAsync(int userId, string newPassword) =>
        _adminService.ResetPasswordAsync(userId, newPassword);

    public Task<IReadOnlyList<AdminRoleRow>> GetRolesAsync() =>
        _adminService.GetRolesAsync();

    public Task<IReadOnlyList<RolePermissionRow>> GetRolePermissionsAsync(int roleId) =>
        _adminService.GetRolePermissionsAsync(roleId);

    public Task SaveRolePermissionsAsync(int roleId, IReadOnlyList<RolePermissionAssignment> assignments) =>
        _adminService.SaveRolePermissionsAsync(roleId, assignments);

    public Task CreateRoleAsync(string name, string description) =>
        _adminService.CreateRoleAsync(name, description);

    public Task UpdateRoleAsync(int roleId, string name, string description) =>
        _adminService.UpdateRoleAsync(roleId, name, description);

    // --- Branches ---
    public Task<IReadOnlyList<BranchListRow>> GetBranchesAsync(string? search, BranchStatus? status) =>
        _branchService.GetBranchesAsync(search, status);

    public Task<Branch?> GetBranchByIdAsync(int id) =>
        _branchService.GetByIdAsync(id);

    public Task CreateBranchAsync(CreateBranchRequest request) =>
        _branchService.CreateAsync(request);

    public Task UpdateBranchAsync(UpdateBranchRequest request) =>
        _branchService.UpdateAsync(request);

    // --- Approvals ---
    public Task<ApprovalInboxContext> GetApprovalsContextAsync() =>
        _approvalsService.GetContextAsync();

    public Task<ApprovalInboxStats> GetApprovalsStatsAsync(int? branchId) =>
        _approvalsService.GetStatsAsync(branchId);

    public Task<ApprovalInboxPage> GetPendingApprovalsAsync(ApprovalInboxFilter filter) =>
        _approvalsService.GetPendingAsync(filter);

    public Task ApproveAsync(int id, string? remarks) =>
        _approvalsService.ApproveAsync(id, remarks);

    public Task RejectAsync(int id, string? remarks) =>
        _approvalsService.RejectAsync(id, remarks);

    // --- Audit Log ---
    public Task<AuditLogContext> GetAuditLogContextAsync() =>
        _auditLogService.GetContextAsync();

    public Task<AuditLogPage> GetAuditLogPageAsync(AuditLogFilter filter) =>
        _auditLogService.GetPageAsync(filter);
}
