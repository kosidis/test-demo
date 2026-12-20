using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CustomerService.Application.Errors;
using CustomerService.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace CustomerService.Application.Identity;

public class AuthService(
    IUserRepository users,
    ISessionStore sessions,
    IPasswordCredentials passwords,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private const string InvalidCredentials = "Invalid username or password.";

    public async Task<LoginResponse> LoginAsync(LoginCredentials request, CancellationToken cancellationToken)
    {
        var username = User.NormalizeUsername(request.Username);
        var user = await users.FindByUsernameAsync(username, cancellationToken);

        if (!passwords.Verify(user?.PasswordHash, request.Password) || user is null)
        {
            logger.LogInformation("{Event}", "SignInFailed");
            throw new UnauthorizedException(InvalidCredentials);
        }

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var session = new Session(HashToken(token), user.Id, timeProvider.GetUtcNow());
        await sessions.AddAsync(session, cancellationToken);

        return new LoginResponse(token, user.Username, user.Role, user.MustChangePassword);
    }

    public async Task LogoutAsync(string token, CancellationToken cancellationToken)
    {
        var removed = await sessions.DeleteAsync(HashToken(token), cancellationToken);
        if (removed)
        {
            logger.LogInformation("{Event}", "SignedOut");
        }
    }

    public async Task<CurrentUserResponse> GetCurrentAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken)
            ?? throw new UnauthorizedException(InvalidCredentials);
        return new CurrentUserResponse(user.Username, user.Role, user.MustChangePassword);
    }

    public Task<SessionUser?> FindSessionUserAsync(string token, CancellationToken cancellationToken) =>
        sessions.FindAsync(HashToken(token), cancellationToken);

    public async Task ChangePasswordAsync(int userId, PasswordChange request, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken)
            ?? throw new UnauthorizedException(InvalidCredentials);

        if (!passwords.Verify(user.PasswordHash, request.CurrentPassword))
        {
            throw new FieldValidationException("currentPassword", "The current password is incorrect.");
        }

        try
        {
            user.ChangePassword(request.CurrentPassword, request.NewPassword, passwords.Hash);
        }
        catch (PasswordChangeException exception)
        {
            throw new FieldValidationException("newPassword", exception.Message);
        }
        await users.UpdateAsync(user, cancellationToken);
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
