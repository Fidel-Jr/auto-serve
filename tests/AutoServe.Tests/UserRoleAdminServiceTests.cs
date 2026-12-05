using AutoServe.Entities.Auth;
using AutoServe.Services.Auth;
using AutoServe.Tests.Testing;
using Microsoft.AspNetCore.Identity;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class UserRoleAdminServiceTests
{
    [Fact]
    public async Task BranchManager_DoesNotSeeAdministratorOrOtherBranches()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var otherBranch = new BranchEntity
        {
            BranchCode = "BR-02",
            Name = "North Branch",
            Address = "456 North Ave",
            ContactNumber = "09170000002"
        };
        db.Branches.Add(otherBranch);

        var adminRole = new Role { Name = RoleNames.Administrator, Description = "Admin", IsSystem = true };
        var managerRole = new Role { Name = RoleNames.BranchManager, Description = "Manager", IsSystem = true };
        var advisorRole = new Role { Name = RoleNames.ServiceAdvisor, Description = "Advisor", IsSystem = true };
        db.Roles.AddRange(adminRole, managerRole, advisorRole);
        await db.SaveChangesAsync();

        var adminUser = new User
        {
            Username = "sysadmin",
            PasswordHash = "hash",
            FullName = "System Admin",
            BranchId = seed.Branch.Id,
            RoleId = adminRole.Id,
            Status = UserStatus.Active,
            CreatedBy = seed.User.Id
        };
        var branchStaff = new User
        {
            Username = "advisor1",
            PasswordHash = "hash",
            FullName = "Branch Advisor",
            BranchId = seed.Branch.Id,
            RoleId = advisorRole.Id,
            Status = UserStatus.Active,
            CreatedBy = seed.User.Id
        };
        var otherBranchStaff = new User
        {
            Username = "advisor2",
            PasswordHash = "hash",
            FullName = "Other Branch Advisor",
            BranchId = otherBranch.Id,
            RoleId = advisorRole.Id,
            Status = UserStatus.Active,
            CreatedBy = seed.User.Id
        };
        db.Users.AddRange(adminUser, branchStaff, otherBranchStaff);
        await db.SaveChangesAsync();

        var service = new UserRoleAdminService(
            database.CreateFactory(),
            new FakeCurrentUser(Permissions.BranchesViewAll)
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.BranchManager
            },
            new PasswordHasher<User>());

        var context = await service.GetUsersContextAsync();
        Assert.Single(context.Branches);
        Assert.Equal(seed.Branch.Id, context.Branches[0].Id);
        Assert.DoesNotContain(context.Roles, r => r.Name == RoleNames.Administrator);

        var users = await service.GetUsersAsync();
        Assert.DoesNotContain(users, u => u.Username == "sysadmin");
        Assert.DoesNotContain(users, u => u.Username == "advisor2");
        Assert.Contains(users, u => u.Username == "advisor1");
    }

    [Fact]
    public async Task BranchManager_CannotEditOrResetAdministrator_OrAssignAdminRoleOrOtherBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var otherBranch = new BranchEntity
        {
            BranchCode = "BR-02",
            Name = "North Branch",
            Address = "456 North Ave",
            ContactNumber = "09170000002"
        };
        db.Branches.Add(otherBranch);

        var adminRole = new Role { Name = RoleNames.Administrator, Description = "Admin", IsSystem = true };
        var advisorRole = new Role { Name = RoleNames.ServiceAdvisor, Description = "Advisor", IsSystem = true };
        db.Roles.AddRange(adminRole, advisorRole);
        await db.SaveChangesAsync();

        var adminUser = new User
        {
            Username = "sysadmin",
            PasswordHash = "hash",
            FullName = "System Admin",
            BranchId = seed.Branch.Id,
            RoleId = adminRole.Id,
            Status = UserStatus.Active,
            CreatedBy = seed.User.Id
        };
        var branchStaff = new User
        {
            Username = "advisor1",
            PasswordHash = "hash",
            FullName = "Branch Advisor",
            BranchId = seed.Branch.Id,
            RoleId = advisorRole.Id,
            Status = UserStatus.Active,
            CreatedBy = seed.User.Id
        };
        db.Users.AddRange(adminUser, branchStaff);
        await db.SaveChangesAsync();

        var service = new UserRoleAdminService(
            database.CreateFactory(),
            new FakeCurrentUser(Permissions.BranchesViewAll)
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.BranchManager
            },
            new PasswordHasher<User>());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateUserAsync(new UpdateAdminUserRequest(
                adminUser.Id, "Hacked Admin", null, seed.Branch.Id, advisorRole.Id, UserStatus.Inactive)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ResetPasswordAsync(adminUser.Id, "newpass123"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateUserAsync(new UpdateAdminUserRequest(
                branchStaff.Id, branchStaff.FullName, null, seed.Branch.Id, adminRole.Id, UserStatus.Active)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateUserAsync(new CreateAdminUserRequest(
                "newadmin", "pass123", "New Admin", null, seed.Branch.Id, adminRole.Id, UserStatus.Active)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateUserAsync(new CreateAdminUserRequest(
                "otheruser", "pass123", "Other User", null, otherBranch.Id, advisorRole.Id, UserStatus.Active)));
    }
}
