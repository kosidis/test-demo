using CustomerService.Application.Contracts;

namespace CustomerService.Application.Services;

public interface ICustomerService
{
    Task<CustomerResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResponse<CustomerResponse>> ListAsync(ListCustomersQuery query, CancellationToken cancellationToken);

    Task<CustomerResponse> CreateAsync(CustomerDetails details, CancellationToken cancellationToken);

    Task<CustomerResponse> UpdateAsync(Guid id, CustomerDetails details, CancellationToken cancellationToken);

    Task<CustomerResponse> SubmitForReviewAsync(Guid id, CancellationToken cancellationToken);

    Task<CustomerResponse> ApproveAsync(Guid id, long submittedRevision, string reviewer, CancellationToken cancellationToken);

    Task<CustomerResponse> RejectAsync(Guid id, long submittedRevision, string reviewer, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomerReviewResponse>> GetReviewHistoryAsync(Guid id, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
