namespace CustomerService.Domain.Identity;

public class User
{
    private User() { }

    public const int MaxUsernameLength = 100;

    public int Id { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public Role Role { get; private set; }
    public bool MustChangePassword { get; private set; }
    public DateTimeOffset Created { get; private set; }

    public static User Register(string username, string passwordHash, Role role, bool mustChangePassword, DateTimeOffset now)
    {
        var normalized = NormalizeUsername(username);
        if (normalized.Length is 0 or > MaxUsernameLength)
        {
            throw new ArgumentException("A valid username is required.", nameof(username));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return new User
        {
            Username = normalized,
            PasswordHash = passwordHash,
            Role = role,
            MustChangePassword = mustChangePassword,
            Created = now
        };
    }

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();

    public void ChangePassword(string currentPassword, string newPassword, Func<string, string> hashPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword))
        {
            throw new PasswordChangeException("The new password must not be empty.");
        }

        if (newPassword == currentPassword)
        {
            throw new PasswordChangeException("The new password must differ from the current password.");
        }

        var hash = hashPassword(newPassword);
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        PasswordHash = hash;
        MustChangePassword = false;
    }
}

public class PasswordChangeException(string message) : Exception(message);
