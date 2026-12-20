using System.ComponentModel.DataAnnotations;

namespace CustomerService.Api.Contracts;

public record LoginRequest(
    [Display(Name = "Username"), Required(ErrorMessage = "{0} is required.")] string Username,
    [Display(Name = "Password"), Required(ErrorMessage = "{0} is required.")] string Password);

public record ChangePasswordRequest(
    [Display(Name = "Current password"), Required(ErrorMessage = "{0} is required.")] string CurrentPassword,
    [Display(Name = "New password"), Required(ErrorMessage = "{0} is required.")] string NewPassword);
