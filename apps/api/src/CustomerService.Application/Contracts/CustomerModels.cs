namespace CustomerService.Application.Contracts;

public record CustomerDetails(
    string FirstName,
    string LastName,
    string Email,
    string? PhoneNumber,
    string? Domain);

public record ListCustomersQuery(int Page, int PageSize, string? Search);

public record CustomerResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    string? PhoneNumber,
    string? Domain,
    DateTimeOffset Created,
    DateTimeOffset Updated,
    string Status,
    long Revision);

public record CustomerReviewResponse(
    long SubmittedRevision,
    string Reviewer,
    string Outcome,
    string? Reason,
    DateTimeOffset Decided);

public record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
