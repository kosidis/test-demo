using CustomerService.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace CustomerService.Infrastructure.Data;

public class UserRepository(CustomerDbContext dbContext) : IUserRepository
{
    public Task<User?> FindByUsernameAsync(string normalisedUsername, CancellationToken ct) =>
        dbContext.Users.FirstOrDefaultAsync(u => u.Username == normalisedUsername, ct);

    public Task<User?> FindByIdAsync(int id, CancellationToken ct) =>
        dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<bool> AnyAsync(CancellationToken ct) => dbContext.Users.AnyAsync(ct);

    public async Task AddUserAsync(User user, CancellationToken ct)
    {
        await dbContext.Users.AddAsync(user, ct);
        await dbContext.SaveChangesAsync(ct);
    }

    public Task UpdateAsync(User user, CancellationToken ct) => dbContext.SaveChangesAsync(ct);
}
