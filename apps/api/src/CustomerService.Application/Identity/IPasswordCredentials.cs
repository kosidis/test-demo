namespace CustomerService.Application.Identity;

public interface IPasswordCredentials
{
    string Hash(string password);

    // An unknown account supplies a null hash and still incurs the cost of verification.
    bool Verify(string? hash, string password);
}
