using System.ComponentModel.DataAnnotations;
using CustomerService.Domain;

namespace CustomerService.Api.Contracts;

public record CreateCustomerRequest(
    [Display(Name = "First name"), Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 1)] string FirstName,
    [Display(Name = "Last name"), Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 1)] string LastName,
    [Display(Name = "Email"), Required(ErrorMessage = "{0} is required."), EmailAddress, StringLength(256)] string Email,
    [Display(Name = "Phone number"), Phone, StringLength(32)] string? PhoneNumber,
    [Display(Name = "Domain"), StringLength(253)] string? Domain);

public record UpdateCustomerRequest(
    [Display(Name = "First name"), Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 1)] string FirstName,
    [Display(Name = "Last name"), Required(ErrorMessage = "{0} is required."), StringLength(100, MinimumLength = 1)] string LastName,
    [Display(Name = "Email"), Required(ErrorMessage = "{0} is required."), EmailAddress, StringLength(256)] string Email,
    [Display(Name = "Phone number"), Phone, StringLength(32)] string? PhoneNumber,
    [Display(Name = "Domain"), StringLength(253)] string? Domain);

public record ApproveCustomerRequest(
    [Range(typeof(long), "1", "9223372036854775807")] long SubmittedRevision);

public record RejectCustomerRequest(
    [Range(typeof(long), "1", "9223372036854775807")] long SubmittedRevision,
    [Required, StringLength(CustomerReview.MaxReasonLength)] string Reason);

public record CustomerQuery
{
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 20;

    [StringLength(100)]
    public string? Search { get; init; }
}
