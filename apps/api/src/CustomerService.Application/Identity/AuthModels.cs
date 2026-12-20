using CustomerService.Domain.Identity;

namespace CustomerService.Application.Identity;

public record LoginCredentials(string Username, string Password);

public record LoginResponse(string Token, string Username, Role Role, bool MustChangePassword);

public record CurrentUserResponse(string Username, Role Role, bool MustChangePassword);

public record PasswordChange(string CurrentPassword, string NewPassword);

public record SessionUser(int Id, string Username, Role Role, bool MustChangePassword);
