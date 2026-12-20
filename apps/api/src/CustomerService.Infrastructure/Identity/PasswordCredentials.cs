using CustomerService.Application.Identity;
using Microsoft.AspNetCore.Identity;

namespace CustomerService.Infrastructure.Identity;

public class PasswordCredentials : IPasswordCredentials
{
    private static readonly object PasswordSubject = new();
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword(PasswordSubject, "dummy-password");

    public string Hash(string password) => Hasher.HashPassword(PasswordSubject, password);

    public bool Verify(string? hash, string password)
    {
        var result = Hasher.VerifyHashedPassword(PasswordSubject, hash ?? DummyHash, password);
        return hash is not null && result != PasswordVerificationResult.Failed;
    }
}
