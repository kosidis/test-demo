using System.Reflection;
using CustomerService.Api.Auth;
using CustomerService.Api.Contracts;
using CustomerService.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using CustomerService.Application.Contracts;
using CustomerService.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace CustomerService.UnitTests.Controllers;

public class CustomersControllerTests
{
    private readonly Mock<ICustomerService> _service = new(MockBehavior.Strict);
    private readonly CustomersController _sut;

    public CustomersControllerTests()
    {
        _sut = new CustomersController(_service.Object);
    }

    [Fact]
    public async Task List_ReturnsOkWithPage()
    {
        var query = new CustomerQuery { Page = 2, PageSize = 10, Search = "Jane" };
        var page = new PagedResponse<CustomerResponse>([BuildResponse()], 2, 10, 1);
        var applicationQuery = new ListCustomersQuery(2, 10, "Jane");
        _service.Setup(s => s.ListAsync(applicationQuery, It.IsAny<CancellationToken>())).ReturnsAsync(page);

        var result = await _sut.List(query, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(page, ok.Value);
    }

    [Fact]
    public async Task GetById_ReturnsOkWithCustomer()
    {
        var customer = BuildResponse();
        _service.Setup(s => s.GetByIdAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(customer);

        var result = await _sut.GetById(customer.Id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(customer, ok.Value);
    }

    [Fact]
    public async Task Create_ReturnsCreatedAtGetById()
    {
        var request = new CreateCustomerRequest("Jane", "Doe", "jane@example.com", "+44 20 7946 0000", "example.com");
        var details = new CustomerDetails("Jane", "Doe", "jane@example.com", "+44 20 7946 0000", "example.com");
        var customer = BuildResponse();
        _service.Setup(s => s.CreateAsync(details, It.IsAny<CancellationToken>())).ReturnsAsync(customer);

        var result = await _sut.Create(request, CancellationToken.None);

        var created = Assert.IsType<CreatedAtRouteResult>(result.Result);
        Assert.Equal(nameof(CustomersController.GetById), created.RouteName);
        Assert.Equal(customer.Id, created.RouteValues!["id"]);
        Assert.Same(customer, created.Value);
    }

    [Fact]
    public async Task Update_ReturnsOkWithUpdatedCustomer()
    {
        var customer = BuildResponse();
        var request = new UpdateCustomerRequest("Jane", "Doe", "jane@example.com", "+44 20 7946 0000", "example.com");
        var details = new CustomerDetails("Jane", "Doe", "jane@example.com", "+44 20 7946 0000", "example.com");
        _service.Setup(s => s.UpdateAsync(customer.Id, details, It.IsAny<CancellationToken>())).ReturnsAsync(customer);

        var result = await _sut.Update(customer.Id, request, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(customer, ok.Value);
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete(id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        _service.Verify(s => s.DeleteAsync(id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(nameof(CustomersController.Create))]
    [InlineData(nameof(CustomersController.Update))]
    [InlineData(nameof(CustomersController.Delete))]
    public void Create_Update_Delete_RequireAdminOnlyPolicy(string method)
    {
        var attribute = typeof(CustomersController).GetMethod(method)!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(AuthPolicies.AdminOnly, attribute.Policy);
    }

    [Theory]
    [InlineData(nameof(CustomersController.List))]
    [InlineData(nameof(CustomersController.GetById))]
    public void List_GetById_HaveNoPolicyOverride(string method)
    {
        var info = typeof(CustomersController).GetMethod(method)!;

        Assert.Null(info.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(typeof(CustomersController).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void AdminOnlyPolicy_RequiresPasswordChangedRequirement()
    {
        var options = new AuthorizationOptions();
        AuthPolicies.Configure(options);

        var policy = options.GetPolicy(AuthPolicies.AdminOnly);

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, r => r is PasswordChangedRequirement);
    }

    private static CustomerResponse BuildResponse() =>
        new(Guid.NewGuid(), "Jane", "Doe", "jane@example.com", null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Draft", 1);
}
