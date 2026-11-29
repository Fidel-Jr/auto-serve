using AutoServe.Data;
using AutoServe.Entities.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.Auth
{
    public interface IAuthService
    {
        Task<User> LoginAsync(string username, string password);
    }

    public class AuthService : IAuthService
    {
        private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
        private readonly IPasswordHasher<User> _passwordHasher;

        public AuthService(
            IDbContextFactory<AppDbContext> dbContextFactory,
            IPasswordHasher<User> passwordHasher)
        {
            _dbContextFactory = dbContextFactory;
            _passwordHasher = passwordHasher;
        }

        public async Task<User> LoginAsync(string username, string password)
        {
            await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

            var normalizedUsername = username?.Trim() ?? string.Empty;
            var providedPassword = password ?? string.Empty;

            var user = await dbContext.Users
                .Include(u => u.Role)
                .Include(u => u.Branch)
                .FirstOrDefaultAsync(u => u.Username == normalizedUsername);

            if (user is null)
            {
                throw new UnauthorizedAccessException("Invalid username or password.");
            }

            if (user.Status != UserStatus.Active)
            {
                throw new UnauthorizedAccessException(user.Status == UserStatus.Suspended
                    ? "This account is suspended. Contact your administrator."
                    : "This account is inactive. Contact your administrator.");
            }

            var verificationResult = _passwordHasher.VerifyHashedPassword(
                user, user.PasswordHash, providedPassword);

            if (verificationResult == PasswordVerificationResult.Failed)
            {
                throw new UnauthorizedAccessException("Invalid username or password.");
            }

            if (verificationResult == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = _passwordHasher.HashPassword(user, providedPassword);
                user.UpdatedAt = DateTime.UtcNow;
                await dbContext.SaveChangesAsync();
            }

            return user;
        }
    }
}
