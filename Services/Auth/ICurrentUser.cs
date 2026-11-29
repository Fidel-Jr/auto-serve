using System.Security.Claims;

namespace AutoServe.Services.Auth;

public interface ICurrentUser
{
    ClaimsPrincipal Principal { get; }
    bool IsAuthenticated { get; }
    int? UserId { get; }
    int? BranchId { get; }
    string? RoleName { get; }
    bool HasPermission(string permission);
    void EnsurePermission(string permission);
}

public sealed class CurrentUser : ICurrentUser
{
    private readonly AuthStateProvider _authStateProvider;

    public CurrentUser(AuthStateProvider authStateProvider)
    {
        _authStateProvider = authStateProvider;
    }

    public ClaimsPrincipal Principal => _authStateProvider.Principal;

    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;

    public int? UserId =>
        int.TryParse(Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    public int? BranchId =>
        int.TryParse(Principal.FindFirst("branch_id")?.Value, out var id) ? id : null;

    public string? RoleName => Principal.FindFirst(ClaimTypes.Role)?.Value;

    public bool HasPermission(string permission) =>
        IsAuthenticated && Principal.HasClaim(PermissionClaims.Type, permission);

    public void EnsurePermission(string permission)
    {
        if (!HasPermission(permission))
        {
            throw new UnauthorizedAccessException(
                $"You do not have permission to perform this action ({permission}).");
        }
    }
}
