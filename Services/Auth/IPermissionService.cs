using AutoServe.Data;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.Auth;

public interface IPermissionService
{
    Task<IReadOnlyList<string>> GetCodesForRoleAsync(string roleName);
    Task<bool> RoleHasPermissionAsync(string roleName, string permission);
    Task<bool> RequiresOwnerApprovalAsync(string roleName, string permission);
}

public sealed class PermissionService : IPermissionService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;

    public PermissionService(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<string>> GetCodesForRoleAsync(string roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return Array.Empty<string>();
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        return await dbContext.RolePermissions
            .Where(rolePermission => rolePermission.Role!.Name == roleName)
            .Select(rolePermission => rolePermission.Permission!.Code)
            .Distinct()
            .ToListAsync();
    }

    public async Task<bool> RoleHasPermissionAsync(string roleName, string permission)
    {
        if (string.IsNullOrWhiteSpace(roleName) || string.IsNullOrWhiteSpace(permission))
        {
            return false;
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        return await dbContext.RolePermissions
            .AnyAsync(rolePermission =>
                rolePermission.Role!.Name == roleName &&
                rolePermission.Permission!.Code == permission);
    }

    public async Task<bool> RequiresOwnerApprovalAsync(string roleName, string permission)
    {
        if (string.IsNullOrWhiteSpace(roleName) || string.IsNullOrWhiteSpace(permission))
        {
            return false;
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        return await dbContext.RolePermissions
            .AnyAsync(rolePermission =>
                rolePermission.Role!.Name == roleName &&
                rolePermission.Permission!.Code == permission &&
                rolePermission.RequiresOwnerApproval);
    }
}
