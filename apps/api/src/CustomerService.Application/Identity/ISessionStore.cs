namespace CustomerService.Application.Identity;

public interface ISessionStore
{
    Task<SessionUser?> FindAsync(string tokenHash, CancellationToken cancellationToken);

    Task AddAsync(Session session, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string tokenHash, CancellationToken cancellationToken);
}
