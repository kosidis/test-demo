namespace CustomerService.Application.Identity;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginCredentials request, CancellationToken cancellationToken);

    Task LogoutAsync(string token, CancellationToken cancellationToken);

    Task<CurrentUserResponse> GetCurrentAsync(int userId, CancellationToken cancellationToken);

    Task<SessionUser?> FindSessionUserAsync(string token, CancellationToken cancellationToken);

    Task ChangePasswordAsync(int userId, PasswordChange request, CancellationToken cancellationToken);
}
