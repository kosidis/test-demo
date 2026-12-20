using CustomerService.Domain;

namespace CustomerService.UnitTests.Domain;

public class CustomerTests
{
    private static readonly DateTimeOffset RegisteredAt = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DecidedAt = RegisteredAt.AddHours(1);
    private static readonly EmailAddress Email = new("jane@example.com");

    [Fact]
    public void Register_ValidContactDetails_CreatesDraftWithNormalizedEmail()
    {
        var localTime = RegisteredAt.ToOffset(TimeSpan.FromHours(2));
        var customer = Customer.Register(" Jane ", " Doe ", new EmailAddress(" JANE@example.com "), null, null,
            localTime);

        Assert.Equal(CustomerStatus.Draft, customer.Status);
        Assert.Equal(1, customer.Revision);
        Assert.Equal("Jane", customer.FirstName);
        Assert.Equal(Email, new EmailAddress(customer.Email));
        Assert.Equal(localTime, customer.Created);
        Assert.Equal(localTime, customer.Updated);
        Assert.Equal(localTime.Offset, customer.Created.Offset);
        Assert.Equal(localTime.Offset, customer.Updated.Offset);
        Assert.Empty(customer.Reviews);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("jane@")]
    public void EmailAddress_InvalidInput_RejectsBeforeRegistration(string? input) =>
        Assert.Throws<CustomerValidationException>(() => new EmailAddress(input));

    [Fact]
    public void Approve_Draft_RejectsDecision()
    {
        var customer = RegisterCustomer();

        Assert.Throws<CustomerStateException>(() => customer.Approve(customer.Revision, "reviewer", DecidedAt));
        Assert.Equal(CustomerStatus.Draft, customer.Status);
        Assert.Empty(customer.Reviews);
    }

    [Fact]
    public void ChangeContactDetails_PendingReview_LeavesSubmittedDetailsIntact()
    {
        var customer = RegisterCustomer();
        customer.SubmitForReview(RegisteredAt);
        var submittedRevision = customer.Revision;

        Assert.Throws<CustomerStateException>(() =>
            customer.ChangeContactDetails(" Janet ", " Doe ", Email, null, null, DecidedAt));

        Assert.Equal("Jane", customer.FirstName);
        Assert.Equal(submittedRevision, customer.Revision);
        Assert.Throws<CustomerStateException>(() => customer.SubmitForReview(DecidedAt));
    }

    [Fact]
    public void ChangeContactDetails_InvalidLastName_LeavesAllFieldsIntact()
    {
        var customer = RegisterCustomer();

        Assert.Throws<CustomerValidationException>(() =>
            customer.ChangeContactDetails("Janet", " ", Email, null, null, DecidedAt));

        Assert.Equal("Jane", customer.FirstName);
        Assert.Equal(1, customer.Revision);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Reject_MissingReason_RemainsPending(string reason)
    {
        var customer = RegisterCustomer();
        customer.SubmitForReview(RegisteredAt);

        Assert.Throws<CustomerValidationException>(() => customer.Reject(customer.Revision, "reviewer", reason, DecidedAt));
        Assert.Equal(CustomerStatus.PendingReview, customer.Status);
        Assert.Empty(customer.Reviews);
    }

    [Fact]
    public void Approve_PreviousSubmission_RequiresLatestRevisionAndPreservesHistory()
    {
        var customer = RegisterCustomer();
        customer.SubmitForReview(RegisteredAt);
        var firstSubmission = customer.Revision;
        customer.Reject(firstSubmission, "first-reviewer", " Correct the name ", DecidedAt);
        Assert.Equal(CustomerStatus.Draft, customer.Status);

        customer.ChangeContactDetails("Janet", "Doe", Email, null, null, DecidedAt);
        customer.SubmitForReview(DecidedAt);
        var latestSubmission = customer.Revision;

        Assert.Throws<CustomerStateException>(() => customer.Approve(firstSubmission, "second-reviewer", DecidedAt));
        customer.Approve(latestSubmission, "second-reviewer", DecidedAt);

        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.Equal(DecidedAt, customer.Updated);
        Assert.Collection(customer.Reviews,
            rejected =>
            {
                Assert.Equal(firstSubmission, rejected.SubmittedRevision);
                Assert.Equal("first-reviewer", rejected.Reviewer);
                Assert.Equal(ReviewOutcome.Rejected, rejected.Outcome);
                Assert.Equal("Correct the name", rejected.Reason);
            },
            approved =>
            {
                Assert.Equal(latestSubmission, approved.SubmittedRevision);
                Assert.Equal("second-reviewer", approved.Reviewer);
                Assert.Equal(ReviewOutcome.Approved, approved.Outcome);
                Assert.Null(approved.Reason);
                Assert.Equal(DecidedAt, approved.Decided);
            });
        Assert.Throws<CustomerStateException>(() => customer.SubmitForReview(DecidedAt));
    }

    private static Customer RegisterCustomer() =>
        Customer.Register("Jane", "Doe", Email, null, null, RegisteredAt);
}
