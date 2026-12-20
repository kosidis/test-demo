namespace CustomerService.Application.Identity;

public sealed class Session(string tokenHash, int userId, DateTimeOffset created)
{
    // Sessions retain only the SHA-256 hash of the opaque token.
    public string TokenHash { get; } = tokenHash;
    public int UserId { get; } = userId;
    public DateTimeOffset Created { get; } = created;
}
