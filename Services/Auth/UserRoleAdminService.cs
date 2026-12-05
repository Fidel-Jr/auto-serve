using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.Auth;

public sealed record AdminBranchOption(int Id, string Name, string BranchCode);

public sealed record AdminRoleOption(int Id, string Name, string Description, bool IsSystem);

public sealed record AdminUsersContext(
    IReadOnlyList<AdminBranchOption> Branches,
    IReadOnlyList<AdminRoleOption> Roles);

public sealed record AdminUserRow(
    int Id,
    string Username,
    string FullName,
    string? ContactNumber,
    int BranchId,
    string BranchName,
    string BranchCode,
    int RoleId,
    string RoleName,
    UserStatus Status,
    DateTime UpdatedAt);

public sealed record CreateAdminUserRequest(
    string Username,
    string Password,
    string FullName,
    string? ContactNumber,
    int BranchId,
    int RoleId,
    UserStatus Status);

public sealed record UpdateAdminUserRequest(
    int Id,
    string FullName,
    string? ContactNumber,
    int BranchId,
    int RoleId,
    UserStatus Status);

public sealed record AdminRoleRow(
    int Id,
    string Name,
    string Description,
    bool IsSystem,
    int UserCount,
    int PermissionCount);

public sealed record RolePermissionRow(
    int PermissionId,
    string Code,
    string Module,
    string Action,
    string Description,
    bool IsAssigned,
    bool RequiresOwnerApproval);

public sealed record RolePermissionAssignment(
    int PermissionId,
    bool IsAssigned,
    bool RequiresOwnerApproval);

public interface IUserRoleAdminService
{
    Task<AdminUsersContext> GetUsersContextAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminUserRow>> GetUsersAsync(
        int? branchId = null,
        int? roleId = null,
        UserStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    Task<User> CreateUserAsync(
        CreateAdminUserRequest request,
        CancellationToken cancellationToken = default);

    Task<User> UpdateUserAsync(
        UpdateAdminUserRequest request,
        CancellationToken cancellationToken = default);

    Task ResetPasswordAsync(
        int userId,
        string newPassword,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminRoleRow>> GetRolesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RolePermissionRow>> GetRolePermissionsAsync(
        int roleId,
        CancellationToken cancellationToken = default);

    Task SaveRolePermissionsAsync(
        int roleId,
        IReadOnlyList<RolePermissionAssignment> assignments,
        CancellationToken cancellationToken = default);

    Task<Role> CreateRoleAsync(
        string name,
        string description,
        CancellationToken cancellationToken = default);

    Task<Role> UpdateRoleAsync(
        int id,
        string name,
        string description,
        CancellationToken cancellationToken = default);
}

public sealed class UserRoleAdminService : IUserRoleAdminService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;
    private readonly IPasswordHasher<User> _passwordHasher;

    public UserRoleAdminService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser,
        IPasswordHasher<User> passwordHasher)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
        _passwordHasher = passwordHasher;
    }

    public async Task<AdminUsersContext> GetUsersContextAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.UsersView);

        var canViewAllBranches = _currentUser.HasPermission(Permissions.BranchesViewAll);
        var isAdministrator = IsAdministratorCaller();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branchQuery = dbContext.Branches
            .AsNoTracking()
            .Where(b => !b.IsDeleted);

        if (!canViewAllBranches && _currentUser.BranchId is int ownBranch)
        {
            branchQuery = branchQuery.Where(b => b.Id == ownBranch);
        }

        var branches = await branchQuery
            .OrderBy(b => b.Name)
            .Select(b => new AdminBranchOption(b.Id, b.Name, b.BranchCode))
            .ToListAsync(cancellationToken);

        var roleQuery = dbContext.Roles
            .AsNoTracking()
            .Where(r => !r.IsDeleted);

        if (!isAdministrator)
        {
            roleQuery = roleQuery.Where(r => r.Name != RoleNames.Administrator);
        }

        var roles = await roleQuery
            .OrderBy(r => r.Name)
            .Select(r => new AdminRoleOption(r.Id, r.Name, r.Description, r.IsSystem))
            .ToListAsync(cancellationToken);

        return new AdminUsersContext(branches, roles);
    }

    public async Task<IReadOnlyList<AdminUserRow>> GetUsersAsync(
        int? branchId = null,
        int? roleId = null,
        UserStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.UsersView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Users
            .AsNoTracking()
            .Include(u => u.Branch)
            .Include(u => u.Role)
            .Where(u => !u.IsDeleted);

        if (!_currentUser.HasPermission(Permissions.BranchesViewAll) && _currentUser.BranchId is int ownBranch)
        {
            query = query.Where(u => u.BranchId == ownBranch);
        }
        else if (branchId is > 0)
        {
            query = query.Where(u => u.BranchId == branchId.Value);
        }

        if (!IsAdministratorCaller())
        {
            query = query.Where(u => u.Role == null || u.Role.Name != RoleNames.Administrator);
        }

        if (roleId is > 0)
        {
            query = query.Where(u => u.RoleId == roleId.Value);
        }

        if (status is not null)
        {
            query = query.Where(u => u.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.Like(u.Username, pattern) ||
                EF.Functions.Like(u.FullName, pattern));
        }

        var users = await query
            .OrderBy(u => u.FullName)
            .ToListAsync(cancellationToken);

        return users.Select(u => new AdminUserRow(
            u.Id,
            u.Username,
            u.FullName,
            u.ContactNumber,
            u.BranchId,
            u.Branch?.Name ?? "—",
            u.Branch?.BranchCode ?? "—",
            u.RoleId,
            u.Role?.Name ?? "—",
            u.Status,
            u.UpdatedAt)).ToList();
    }

    public async Task<User> CreateUserAsync(
        CreateAdminUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.UsersCreate);

        var username = (request.Username ?? string.Empty).Trim().ToLowerInvariant();
        var fullName = (request.FullName ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;

        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Username is required.");
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            throw new InvalidOperationException("Password must be at least 6 characters.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new InvalidOperationException("Full name is required.");
        }

        if (request.BranchId <= 0 || request.RoleId <= 0)
        {
            throw new InvalidOperationException("Branch and role are required.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        await EnsureCanManageTargetScopeAsync(dbContext, request.BranchId, request.RoleId, cancellationToken);

        var exists = await dbContext.Users
            .IgnoreQueryFilters()
            .AnyAsync(u => u.Username == username, cancellationToken);

        if (exists)
        {
            throw new InvalidOperationException($"Username '{username}' is already taken.");
        }

        var now = DateTime.UtcNow;
        var user = new User
        {
            Username = username,
            FullName = fullName,
            ContactNumber = string.IsNullOrWhiteSpace(request.ContactNumber) ? null : request.ContactNumber.Trim(),
            BranchId = request.BranchId,
            RoleId = request.RoleId,
            Status = request.Status,
            CreatedBy = _currentUser.UserId ?? 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, password);

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = user.BranchId,
            UserId = _currentUser.UserId,
            Action = "UserCreated",
            TableName = "Users",
            RecordId = user.Id,
            RecordLabel = user.Username,
            Description = $"Created user {user.FullName} ({user.Username}).",
            CreatedAt = now
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return user;
    }

    public async Task<User> UpdateUserAsync(
        UpdateAdminUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _currentUser.EnsurePermission(Permissions.UsersEdit);

        var fullName = (request.FullName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new InvalidOperationException("Full name is required.");
        }

        if (_currentUser.UserId == request.Id && request.Status == UserStatus.Inactive)
        {
            throw new InvalidOperationException("You cannot deactivate your own account.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var user = await dbContext.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == request.Id && !u.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        EnsureCanManageExistingUser(user);
        await EnsureCanManageTargetScopeAsync(dbContext, request.BranchId, request.RoleId, cancellationToken);

        var now = DateTime.UtcNow;
        user.FullName = fullName;
        user.ContactNumber = string.IsNullOrWhiteSpace(request.ContactNumber) ? null : request.ContactNumber.Trim();
        user.BranchId = request.BranchId;
        user.RoleId = request.RoleId;
        user.Status = request.Status;
        user.UpdatedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = user.BranchId,
            UserId = _currentUser.UserId,
            Action = "UserUpdated",
            TableName = "Users",
            RecordId = user.Id,
            RecordLabel = user.Username,
            Description = $"Updated user {user.FullName} ({user.Username}), status: {user.Status}.",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return user;
    }

    public async Task ResetPasswordAsync(
        int userId,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.UsersResetPassword);

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
        {
            throw new InvalidOperationException("New password must be at least 6 characters.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var user = await dbContext.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        EnsureCanManageExistingUser(user);

        var now = DateTime.UtcNow;
        user.PasswordHash = _passwordHasher.HashPassword(user, newPassword);
        user.UpdatedAt = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            BranchId = user.BranchId,
            UserId = _currentUser.UserId,
            Action = "PasswordReset",
            TableName = "Users",
            RecordId = user.Id,
            RecordLabel = user.Username,
            Description = $"Password reset for user {user.Username}.",
            CreatedAt = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AdminRoleRow>> GetRolesAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RolesView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var roles = await dbContext.Roles
            .AsNoTracking()
            .Where(r => !r.IsDeleted)
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);

        var userCounts = await dbContext.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted)
            .GroupBy(u => u.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, cancellationToken);

        var permCounts = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => !rp.IsDeleted)
            .GroupBy(rp => rp.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, cancellationToken);

        return roles.Select(r => new AdminRoleRow(
            r.Id,
            r.Name,
            r.Description,
            r.IsSystem,
            userCounts.GetValueOrDefault(r.Id),
            permCounts.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<IReadOnlyList<RolePermissionRow>> GetRolePermissionsAsync(
        int roleId,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RolesView);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var permissions = await dbContext.Permissions
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Code)
            .ToListAsync(cancellationToken);

        var assigned = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleId == roleId && !rp.IsDeleted)
            .ToDictionaryAsync(rp => rp.PermissionId, cancellationToken);

        return permissions.Select(p =>
        {
            var dot = p.Code.IndexOf('.');
            var module = dot > 0 ? p.Code[..dot] : "General";
            var has = assigned.TryGetValue(p.Id, out var rp);
            return new RolePermissionRow(
                p.Id,
                p.Code,
                module,
                p.Action,
                p.Description,
                has,
                rp?.RequiresOwnerApproval ?? false);
        }).ToList();
    }

    public async Task SaveRolePermissionsAsync(
        int roleId,
        IReadOnlyList<RolePermissionAssignment> assignments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        _currentUser.EnsurePermission(Permissions.RolesEdit);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var role = await dbContext.Roles
            .FirstOrDefaultAsync(r => r.Id == roleId && !r.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Role not found.");

        var existing = await dbContext.RolePermissions
            .IgnoreQueryFilters()
            .Where(rp => rp.RoleId == roleId)
            .ToDictionaryAsync(rp => rp.PermissionId, cancellationToken);

        var now = DateTime.UtcNow;

        foreach (var item in assignments)
        {
            if (existing.TryGetValue(item.PermissionId, out var link))
            {
                link.IsDeleted = !item.IsAssigned;
                link.RequiresOwnerApproval = item.IsAssigned && item.RequiresOwnerApproval;
                link.UpdatedAt = now;
            }
            else if (item.IsAssigned)
            {
                dbContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = roleId,
                    PermissionId = item.PermissionId,
                    RequiresOwnerApproval = item.RequiresOwnerApproval,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        if (_currentUser.BranchId is int branchId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                BranchId = branchId,
                UserId = _currentUser.UserId,
                Action = "RolePermissionsUpdated",
                TableName = "RolePermissions",
                RecordId = role.Id,
                RecordLabel = role.Name,
                Description = $"Updated permissions for role {role.Name}.",
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Role> CreateRoleAsync(
        string name,
        string description,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RolesCreate);

        var trimmedName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new InvalidOperationException("Role name is required.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var exists = await dbContext.Roles
            .IgnoreQueryFilters()
            .AnyAsync(r => r.Name == trimmedName, cancellationToken);

        if (exists)
        {
            throw new InvalidOperationException($"Role '{trimmedName}' already exists.");
        }

        var now = DateTime.UtcNow;
        var role = new Role
        {
            Name = trimmedName,
            Description = (description ?? string.Empty).Trim(),
            IsSystem = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Roles.Add(role);
        await dbContext.SaveChangesAsync(cancellationToken);
        return role;
    }

    public async Task<Role> UpdateRoleAsync(
        int id,
        string name,
        string description,
        CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.RolesEdit);

        var trimmedName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new InvalidOperationException("Role name is required.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var role = await dbContext.Roles
            .FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Role not found.");

        if (!role.IsSystem)
        {
            role.Name = trimmedName;
        }

        role.Description = (description ?? string.Empty).Trim();
        role.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return role;
    }

    private bool IsAdministratorCaller() =>
        string.Equals(_currentUser.RoleName, RoleNames.Administrator, StringComparison.OrdinalIgnoreCase);

    private void EnsureCanManageExistingUser(User user)
    {
        if (!_currentUser.HasPermission(Permissions.BranchesViewAll) &&
            _currentUser.BranchId is int ownBranch &&
            user.BranchId != ownBranch)
        {
            throw new InvalidOperationException("You can only manage users in your own branch.");
        }

        if (!IsAdministratorCaller() &&
            string.Equals(user.Role?.Name, RoleNames.Administrator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only an Administrator can manage an Administrator account.");
        }
    }

    private async Task EnsureCanManageTargetScopeAsync(
        AppDbContext dbContext,
        int branchId,
        int roleId,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.HasPermission(Permissions.BranchesViewAll) &&
            _currentUser.BranchId is int ownBranch &&
            branchId != ownBranch)
        {
            throw new InvalidOperationException("You can only assign users to your own branch.");
        }

        var role = await dbContext.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == roleId && !r.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Role not found.");

        if (!IsAdministratorCaller() &&
            string.Equals(role.Name, RoleNames.Administrator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only an Administrator can assign the Administrator role.");
        }
    }
}
