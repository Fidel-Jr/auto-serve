using AutoServe.Services.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for authentication actions, coordinating between the Login view and auth services.
/// </summary>
public sealed class AuthController
{
    private readonly IAuthService _authService;
    private readonly IPermissionService _permissionService;
    private readonly AuthenticationStateProvider _authStateProvider;

    public AuthController(
        IAuthService authService,
        IPermissionService permissionService,
        AuthenticationStateProvider authStateProvider)
    {
        _authService = authService;
        _permissionService = permissionService;
        _authStateProvider = authStateProvider;
    }

    public async Task<(bool Success, string? ErrorMessage)> LoginAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return (false, "Please enter your username and password.");
        }

        try
        {
            var user = await _authService.LoginAsync(username, password);
            var permissions = await _permissionService.GetCodesForRoleAsync(user.Role?.Name ?? string.Empty);

            if (_authStateProvider is AuthStateProvider authStateProvider)
            {
                authStateProvider.MarkUserAsAuthenticated(user, permissions);
            }

            return (true, null);
        }
        catch (UnauthorizedAccessException exception)
        {
            return (false, exception.Message);
        }
        catch (Exception)
        {
            return (false, "Unable to sign in right now. Please try again.");
        }
    }
}
