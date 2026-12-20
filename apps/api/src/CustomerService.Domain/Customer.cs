namespace CustomerService.Domain;

public class Customer
{
    private readonly List<CustomerReview> _reviews = [];

    private Customer() { }

    public Guid Id { get; private set; }
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? PhoneNumber { get; private set; }
    public string? Domain { get; private set; }
    public DateTimeOffset Created { get; private set; }
    public DateTimeOffset Updated { get; private set; }
    public CustomerStatus Status { get; private set; }
    public long Revision { get; private set; }
    public IReadOnlyList<CustomerReview> Reviews => _reviews.AsReadOnly();

    public static Customer Register(
        string firstName, string lastName, EmailAddress email, string? phoneNumber, string? domain, DateTimeOffset now)
    {
        var customer = new Customer { Id = Guid.NewGuid(), Created = now, Status = CustomerStatus.Draft };
        customer.ChangeContactDetails(firstName, lastName, email, phoneNumber, domain, now);
        return customer;
    }

    public void ChangeContactDetails(
        string firstName, string lastName, EmailAddress email, string? phoneNumber, string? domain, DateTimeOffset now)
    {
        if (Status == CustomerStatus.PendingReview)
        {
            throw new CustomerStateException("Contact details cannot change while the customer is awaiting review.");
        }

        ArgumentNullException.ThrowIfNull(email);
        var newFirstName = RequiredText(firstName, 100, "First name");
        var newLastName = RequiredText(lastName, 100, "Last name");
        var newPhoneNumber = OptionalText(phoneNumber, 32, "Phone number");
        var newDomain = OptionalText(domain, 253, "Domain");

        FirstName = newFirstName;
        LastName = newLastName;
        Email = email.Value;
        PhoneNumber = newPhoneNumber;
        Domain = newDomain;
        RecordChange(now);
    }

    public void SubmitForReview(DateTimeOffset now)
    {
        if (Status != CustomerStatus.Draft)
        {
            throw new CustomerStateException("Only draft customers can be submitted for review.");
        }

        Status = CustomerStatus.PendingReview;
        RecordChange(now);
    }

    public void Approve(long submittedRevision, string reviewer, DateTimeOffset now) =>
        Decide(submittedRevision, reviewer, ReviewOutcome.Approved, null, now);

    public void Reject(long submittedRevision, string reviewer, string reason, DateTimeOffset now) =>
        Decide(submittedRevision, reviewer, ReviewOutcome.Rejected, reason, now);

    private void Decide(long submittedRevision, string reviewer, ReviewOutcome outcome, string? reason, DateTimeOffset now)
    {
        if (Status != CustomerStatus.PendingReview)
        {
            throw new CustomerStateException("Only customers awaiting review can receive a decision.");
        }

        if (Revision != submittedRevision)
        {
            throw new CustomerStateException("The submitted details have changed. Review the latest submission.");
        }

        var reviewerId = RequiredText(reviewer, CustomerReview.MaxReviewerLength, "Reviewer");
        var rejectionReason = outcome == ReviewOutcome.Rejected
            ? RequiredText(reason, CustomerReview.MaxReasonLength, "Rejection reason")
            : null;
        _reviews.Add(new CustomerReview(submittedRevision, reviewerId, outcome, rejectionReason, now));
        Status = outcome == ReviewOutcome.Approved ? CustomerStatus.Active : CustomerStatus.Draft;
        RecordChange(now);
    }

    private void RecordChange(DateTimeOffset now)
    {
        Updated = now;
        Revision++;
    }

    private static string RequiredText(string? value, int maxLength, string field) =>
        OptionalText(value, maxLength, field) ?? throw new CustomerValidationException($"{field} is required.");

    private static string? OptionalText(string? value, int maxLength, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new CustomerValidationException($"{field} must be at most {maxLength} characters.");
        }

        return trimmed;
    }
}
