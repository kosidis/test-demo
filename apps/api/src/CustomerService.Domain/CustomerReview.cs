namespace CustomerService.Domain;

public enum CustomerStatus
{
    Draft = 0,
    PendingReview = 1,
    Active = 2
}

public enum ReviewOutcome
{
    Approved = 0,
    Rejected = 1
}

public class CustomerReview
{
    public const int MaxReviewerLength = 100;
    public const int MaxReasonLength = 500;

    internal CustomerReview(long submittedRevision, string reviewer, ReviewOutcome outcome, string? reason, DateTimeOffset decided)
    {
        SubmittedRevision = submittedRevision;
        Reviewer = reviewer;
        Outcome = outcome;
        Reason = reason;
        Decided = decided;
    }

    public long SubmittedRevision { get; private set; }
    public string Reviewer { get; private set; }
    public ReviewOutcome Outcome { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset Decided { get; private set; }
}
