namespace CustomerService.Domain.Identity;

public interface IUserRepository
{
    Task<User?> FindByUsernameAsync(string normalisedUsername, CancellationToken ct);

    Task<User?> FindByIdAsync(int id, CancellationToken ct);

    Task<bool> AnyAsync(CancellationToken ct);

    Task AddUserAsync(User user, CancellationToken ct);

    Task UpdateAsync(User user, CancellationToken ct);
}
