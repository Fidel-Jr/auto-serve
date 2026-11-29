using System.Security.Claims;
using AutoServe.Entities.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace AutoServe.Services.Auth
{
    public class AuthStateProvider : AuthenticationStateProvider
    {
        private ClaimsPrincipal _currentUser = new(new ClaimsIdentity());

        public ClaimsPrincipal Principal => _currentUser;

        public override Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            return Task.FromResult(new AuthenticationState(_currentUser));
        }

        public void MarkUserAsAuthenticated(User user, IEnumerable<string>? permissions = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.Username),
                new(ClaimTypes.GivenName, user.FullName),
                new("branch_id", user.BranchId.ToString())
            };

            if (!string.IsNullOrWhiteSpace(user.Role?.Name))
            {
                claims.Add(new Claim(ClaimTypes.Role, user.Role.Name));
            }

            if (!string.IsNullOrWhiteSpace(user.Branch?.Name))
            {
                claims.Add(new Claim("branch", user.Branch.Name));
            }

            if (permissions is not null)
            {
                foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
                {
                    claims.Add(new Claim(PermissionClaims.Type, permission));
                }
            }

            var identity = new ClaimsIdentity(claims, authenticationType: "AutoServe");
            _currentUser = new ClaimsPrincipal(identity);

            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }

        public void MarkUserAsLoggedOut()
        {
            _currentUser = new ClaimsPrincipal(new ClaimsIdentity());
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }
    }
}
