using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using AutoServe.Services.Auth;
using Permissions = AutoServe.Services.Auth.Permissions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AutoServe.Data;

public sealed class DatabaseInitializer
{
    private const string AdministratorRoleName = "Administrator";
    private const string AdministratorUsername = "test.admin";
    private const string MainBranchCode = "MAIN";

    private static readonly (string Name, string Description)[] DefaultRoles =
    {
        ("Administrator", "System oversight: manages branches, staff roles and permissions, catalogs, suppliers, and document numbering."),
        ("Branch Manager", "Runs one branch, manages branch staff, and approves branch purchase, stock, discount, void, and refund requests."),
        ("Service Advisor", "Handles check-in, repair orders, technician assignment, estimate pricing, customer approvals, and front-desk service."),
        ("Inventory Staff", "Manages parts, suppliers, stock movements, parts issues, and purchase requests."),
        ("Cashier", "Generates invoices, records payments, runs POS sales, prints receipts, and tracks unpaid accounts.")
    };

    private static readonly (string Username, string Password, string FullName, string RoleName)[] DefaultUsers =
    {
        ("test.branch_manager", "branchmanager123", "Test Branch Manager", "Branch Manager"),
        ("test.service_advisor", "serviceadvisor123", "Test Service Advisor", "Service Advisor"),
        ("test.inventory_staff", "inventorystaff123", "Test Inventory Staff", "Inventory Staff"),
        ("test.cashier", "cashier123", "Test Cashier", "Cashier")
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IPasswordHasher<User> passwordHasher,
        ILogger<DatabaseInitializer> logger)
    {
        _dbContextFactory = dbContextFactory;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var mainBranch = await EnsureMainBranchAsync(dbContext, cancellationToken);
        await SeedRolesAsync(dbContext, cancellationToken);
        await SeedPermissionsAsync(dbContext, cancellationToken);
        await SeedRolePermissionsAsync(dbContext, cancellationToken);

        var role = await dbContext.Roles
            .IgnoreQueryFilters()
            .SingleAsync(role => role.Name == AdministratorRoleName, cancellationToken);

        var administrator = await dbContext.Users
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(user => user.Username == AdministratorUsername, cancellationToken);

        if (administrator is null)
        {
            var creatorId = await dbContext.Users
                .IgnoreQueryFilters()
                .Select(user => (int?)user.Id)
                .FirstOrDefaultAsync(cancellationToken);

            administrator = new User
            {
                Username = AdministratorUsername,
                PasswordHash = _passwordHasher.HashPassword(null!, "admin123"),
                FullName = "System Administrator",
                BranchId = mainBranch.Id,
                RoleId = role.Id,
                CreatedBy = creatorId ?? 1
            };

            dbContext.Users.Add(administrator);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await SeedUsersAsync(dbContext, administrator, mainBranch.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SeedUsersAsync(
        AppDbContext dbContext,
        User administrator,
        int branchId,
        CancellationToken cancellationToken)
    {
        var existingUsernames = await dbContext.Users
            .IgnoreQueryFilters()
            .Select(user => user.Username)
            .ToListAsync(cancellationToken);

        var existingUsers = existingUsernames.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var roles = await dbContext.Roles
            .IgnoreQueryFilters()
            .Select(role => new { role.Name, role.Id })
            .ToListAsync(cancellationToken);

        var roleIds = roles.ToDictionary(role => role.Name, role => role.Id, StringComparer.OrdinalIgnoreCase);

        var missingUsers = new List<User>();

        foreach (var seed in DefaultUsers)
        {
            if (existingUsers.Contains(seed.Username))
            {
                continue;
            }

            if (!roleIds.TryGetValue(seed.RoleName, out var roleId))
            {
                _logger.LogWarning(
                    "Cannot seed user {Username}: role {Role} was not found.",
                    seed.Username,
                    seed.RoleName);
                continue;
            }

            var user = new User
            {
                Username = seed.Username,
                FullName = seed.FullName,
                BranchId = branchId,
                RoleId = roleId,
                CreatedBy = administrator.Id
            };

            user.PasswordHash = _passwordHasher.HashPassword(user, seed.Password);
            missingUsers.Add(user);
        }

        if (missingUsers.Count == 0)
        {
            _logger.LogInformation("All default test users already exist ({Count}).", existingUsernames.Count);
            return;
        }

        dbContext.Users.AddRange(missingUsers);
        await dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Seeded {Count} test user(s): {Users}",
            missingUsers.Count,
            string.Join(", ", missingUsers.Select(user => user.Username)));
    }

    private static async Task<Branch> EnsureMainBranchAsync(
        AppDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var branch = await dbContext.Branches
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(branch => branch.BranchCode == MainBranchCode, cancellationToken);

        if (branch is not null)
        {
            return branch;
        }

        branch = new Branch
        {
            BranchCode = MainBranchCode,
            Name = "Main Branch",
            Address = "AutoServe Main Branch",
            ContactNumber = "N/A"
        };

        dbContext.Branches.Add(branch);
        await dbContext.SaveChangesAsync(cancellationToken);
        return branch;
    }

    private async Task SeedRolesAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var existingRoles = await dbContext.Roles
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);

        var rolesByName = existingRoles.ToDictionary(role => role.Name, StringComparer.OrdinalIgnoreCase);
        var missingRoles = new List<Role>();
        var descriptionsChanged = false;

        foreach (var seed in DefaultRoles)
        {
            if (rolesByName.TryGetValue(seed.Name, out var role))
            {
                if (role.Description != seed.Description || role.IsDeleted)
                {
                    role.Description = seed.Description;
                    role.IsDeleted = false;
                    role.UpdatedAt = DateTime.UtcNow;
                    descriptionsChanged = true;
                }

                continue;
            }

            missingRoles.Add(new Role
            {
                Name = seed.Name,
                Description = seed.Description,
                IsSystem = true
            });
        }

        if (missingRoles.Count > 0)
        {
            dbContext.Roles.AddRange(missingRoles);
        }

        if (missingRoles.Count > 0 || descriptionsChanged)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (missingRoles.Count > 0)
        {
            _logger.LogInformation(
                "Seeded {Count} role(s): {Roles}",
                missingRoles.Count,
                string.Join(", ", missingRoles.Select(role => role.Name)));
        }
        else
        {
            _logger.LogInformation("All default roles already exist ({Count}).", existingRoles.Count);
        }
    }

    private async Task SeedPermissionsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var existingPermissions = await dbContext.Permissions
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);

        var permissionsByCode = existingPermissions.ToDictionary(permission => permission.Code, StringComparer.Ordinal);
        var added = 0;

        foreach (var code in Permissions.All)
        {
            if (permissionsByCode.TryGetValue(code, out var permission))
            {
                if (permission.IsDeleted)
                {
                    permission.IsDeleted = false;
                    permission.UpdatedAt = DateTime.UtcNow;
                }

                continue;
            }

            var separator = code.IndexOf('.');
            var action = separator >= 0 ? code[(separator + 1)..] : code;

            dbContext.Permissions.Add(new Permission
            {
                Code = code,
                Action = action,
                Description = code
            });

            added++;
        }

        if (added > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded {Count} permission(s).", added);
        }
        else
        {
            _logger.LogInformation("All default permissions already exist ({Count}).", existingPermissions.Count);
        }
    }

    private async Task SeedRolePermissionsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var rolesByName = (await dbContext.Roles
                .IgnoreQueryFilters()
                .ToListAsync(cancellationToken))
            .ToDictionary(role => role.Name, StringComparer.OrdinalIgnoreCase);

        var permissionsByCode = (await dbContext.Permissions
                .IgnoreQueryFilters()
                .ToListAsync(cancellationToken))
            .ToDictionary(permission => permission.Code, StringComparer.Ordinal);

        var existingLinks = await dbContext.RolePermissions
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);

        var linksByKey = existingLinks.ToDictionary(link => (link.RoleId, link.PermissionId));
        var permissionsById = permissionsByCode.Values.ToDictionary(permission => permission.Id);
        var added = 0;

        foreach (var (roleName, codes) in DefaultRolePermissions.ByRole)
        {
            if (!rolesByName.TryGetValue(roleName, out var role))
            {
                _logger.LogWarning("Cannot seed permissions for role {Role}: role was not found.", roleName);
                continue;
            }

            var approvalCodes = DefaultRolePermissions.RequiresOwnerApproval.TryGetValue(roleName, out var approval)
                ? approval.ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            foreach (var code in codes)
            {
                if (!permissionsByCode.TryGetValue(code, out var permission))
                {
                    _logger.LogWarning("Cannot seed permission {Permission}: it was not found.", code);
                    continue;
                }

                var requiresOwnerApproval = approvalCodes.Contains(code);

                if (linksByKey.TryGetValue((role.Id, permission.Id), out var link))
                {
                    if (link.IsDeleted || link.RequiresOwnerApproval != requiresOwnerApproval)
                    {
                        link.IsDeleted = false;
                        link.RequiresOwnerApproval = requiresOwnerApproval;
                        link.UpdatedAt = DateTime.UtcNow;
                    }

                    continue;
                }

                dbContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = permission.Id,
                    RequiresOwnerApproval = requiresOwnerApproval
                });

                added++;
            }
        }

        // Remove permissions the Administrator no longer holds, so existing
        // databases also stop letting Owner/Admin approve or transact.
        if (rolesByName.TryGetValue(RoleNames.Administrator, out var administratorRole))
        {
            var removedCodes = DefaultRolePermissions.RemovedFromAdministrator
                .ToHashSet(StringComparer.Ordinal);

            foreach (var link in existingLinks)
            {
                if (link.IsDeleted || link.RoleId != administratorRole.Id)
                {
                    continue;
                }

                if (permissionsById.TryGetValue(link.PermissionId, out var permission) &&
                    removedCodes.Contains(permission.Code))
                {
                    link.IsDeleted = true;
                    link.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        if (added > 0 || dbContext.ChangeTracker.HasChanges())
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (added > 0)
        {
            _logger.LogInformation("Seeded {Count} role-permission link(s).", added);
        }
    }
}
