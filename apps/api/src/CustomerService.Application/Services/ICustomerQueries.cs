using CustomerService.Application.Contracts;

namespace CustomerService.Application.Services;

public interface ICustomerQueries
{
    Task<PagedResponse<CustomerResponse>> ListAsync(ListCustomersQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomerReviewResponse>?> GetReviewHistoryAsync(Guid id, CancellationToken cancellationToken);
}
