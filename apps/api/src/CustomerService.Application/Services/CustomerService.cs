using CustomerService.Application.Contracts;
using CustomerService.Application.Errors;
using CustomerService.Domain;

namespace CustomerService.Application.Services;

public class CustomerService(ICustomerRepository repository, ICustomerQueries queries, TimeProvider timeProvider) : ICustomerService
{
    public async Task<CustomerResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        return ToResponse(customer);
    }

    public Task<PagedResponse<CustomerResponse>> ListAsync(ListCustomersQuery query, CancellationToken cancellationToken) =>
        queries.ListAsync(query, cancellationToken);

    public async Task<CustomerResponse> CreateAsync(CustomerDetails details, CancellationToken cancellationToken)
    {
        var email = new EmailAddress(details.Email);
        var customer = Customer.Register(details.FirstName, details.LastName, email, details.PhoneNumber, details.Domain, UtcNow);
        await EnsureEmailIsUniqueAsync(email.Value, excludeId: null, cancellationToken);

        await repository.AddAsync(customer, cancellationToken);
        return ToResponse(customer);
    }

    public async Task<CustomerResponse> UpdateAsync(Guid id, CustomerDetails details, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        var email = new EmailAddress(details.Email);
        await EnsureEmailIsUniqueAsync(email.Value, id, cancellationToken);
        customer.ChangeContactDetails(details.FirstName, details.LastName, email, details.PhoneNumber, details.Domain, UtcNow);

        return await SaveAsync(customer, cancellationToken);
    }

    public async Task<CustomerResponse> SubmitForReviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        customer.SubmitForReview(UtcNow);
        return await SaveAsync(customer, cancellationToken);
    }

    public async Task<CustomerResponse> ApproveAsync(Guid id, long submittedRevision, string reviewer, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        customer.Approve(submittedRevision, reviewer, UtcNow);
        return await SaveAsync(customer, cancellationToken);
    }

    public async Task<CustomerResponse> RejectAsync(
        Guid id, long submittedRevision, string reviewer, string reason, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        customer.Reject(submittedRevision, reviewer, reason, UtcNow);
        return await SaveAsync(customer, cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerReviewResponse>> GetReviewHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        await queries.GetReviewHistoryAsync(id, cancellationToken) ?? throw CustomerNotFound(id);

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await FindOrThrowAsync(id, cancellationToken);
        await repository.DeleteAsync(customer, cancellationToken);
    }

    private async Task<Customer> FindOrThrowAsync(Guid id, CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(id, cancellationToken)
        ?? throw CustomerNotFound(id);

    private static NotFoundException CustomerNotFound(Guid id) => new($"Customer '{id}' was not found.");

    private async Task<CustomerResponse> SaveAsync(Customer customer, CancellationToken cancellationToken)
    {
        await repository.UpdateAsync(customer, cancellationToken);
        return ToResponse(customer);
    }

    private async Task EnsureEmailIsUniqueAsync(string email, Guid? excludeId, CancellationToken cancellationToken)
    {
        if (await repository.EmailExistsAsync(email, excludeId, cancellationToken))
        {
            throw ConflictException.DuplicateEmail(email);
        }
    }

    private DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    private static CustomerResponse ToResponse(Customer customer) => new(
        customer.Id,
        customer.FirstName,
        customer.LastName,
        customer.Email,
        customer.PhoneNumber,
        customer.Domain,
        customer.Created,
        customer.Updated,
        customer.Status.ToString(),
        customer.Revision);
}
