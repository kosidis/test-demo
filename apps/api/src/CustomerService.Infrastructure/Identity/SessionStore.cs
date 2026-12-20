using CustomerService.Application.Identity;
using CustomerService.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CustomerService.Infrastructure.Identity;

public class SessionStore(CustomerDbContext dbContext) : ISessionStore
{
    public Task<SessionUser?> FindAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.Sessions
            .Where(session => session.TokenHash == tokenHash)
            .Join(dbContext.Users, session => session.UserId, user => user.Id,
                (_, user) => new SessionUser(user.Id, user.Username, user.Role, user.MustChangePassword))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(Session session, CancellationToken cancellationToken)
    {
        dbContext.Sessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(string tokenHash, CancellationToken cancellationToken) =>
        await dbContext.Sessions.Where(session => session.TokenHash == tokenHash)
            .ExecuteDeleteAsync(cancellationToken) != 0;
}
