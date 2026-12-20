using CustomerService.Application.Contracts;
using CustomerService.Application.Errors;
using CustomerService.Application.Services;
using CustomerService.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CustomerService.Infrastructure.Data;

public class CustomerRepository(CustomerDbContext dbContext) : ICustomerRepository, ICustomerQueries
{
    private const int MaxSearchWords = 5;

    public Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CustomerReviewResponse>?> GetReviewHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.Customers.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => c.Reviews.OrderBy(r => r.SubmittedRevision)
                .Select(r => new CustomerReviewResponse(
                    r.SubmittedRevision, r.Reviewer, r.Outcome.ToString(), r.Reason, r.Decided))
                .ToList())
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResponse<CustomerResponse>> ListAsync(ListCustomersQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // Every word must match some column, so "Ada Lovelace" finds a first and last name pair.
            var words = request.Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(MaxSearchWords);
            foreach (var word in words)
            {
                query = query.Where(c =>
                    c.FirstName.Contains(word) ||
                    c.LastName.Contains(word) ||
                    c.Email.Contains(word));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(c => c.LastName)
            .ThenBy(c => c.FirstName)
            .ThenBy(c => c.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(c => new CustomerResponse(
                c.Id, c.FirstName, c.LastName, c.Email, c.PhoneNumber, c.Domain,
                c.Created, c.Updated, c.Status.ToString(), c.Revision))
            .ToListAsync(cancellationToken);

        return new PagedResponse<CustomerResponse>(items, request.Page, request.PageSize, totalCount);
    }

    public Task<bool> EmailExistsAsync(string email, Guid? excludeId, CancellationToken cancellationToken) =>
        dbContext.Customers.AnyAsync(
            c => c.Email == email && (excludeId == null || c.Id != excludeId),
            cancellationToken);

    public async Task AddAsync(Customer customer, CancellationToken cancellationToken)
    {
        dbContext.Customers.Add(customer);
        await SaveAsync(customer, cancellationToken);
    }

    public Task UpdateAsync(Customer customer, CancellationToken cancellationToken) =>
        SaveAsync(customer, cancellationToken);

    public async Task DeleteAsync(Customer customer, CancellationToken cancellationToken)
    {
        dbContext.Customers.Remove(customer);
        await SaveAsync(customer, cancellationToken);
    }

    private async Task SaveAsync(Customer customer, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new CustomerConcurrencyException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 2601 or 2627 } sql &&
            sql.Message.Contains($"'{CustomerDbContext.CustomerEmailIndex}'", StringComparison.Ordinal))
        {
            throw ConflictException.DuplicateEmail(customer.Email, exception);
        }
    }
}
