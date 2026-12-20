using System.ComponentModel.DataAnnotations;

namespace CustomerService.Domain;

public sealed record EmailAddress
{
    public EmailAddress(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        if (normalized is null || normalized.Length > 256 || !new EmailAddressAttribute().IsValid(normalized))
        {
            throw new CustomerValidationException("A valid email address of at most 256 characters is required.");
        }

        Value = normalized;
    }

    public string Value { get; }
}
