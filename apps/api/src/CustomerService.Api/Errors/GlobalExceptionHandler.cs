using CustomerService.Application.Errors;
using CustomerService.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CustomerService.Api.Errors;

public class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Resource not found"),
            ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
            UnauthorizedException => (StatusCodes.Status401Unauthorized, "Invalid username or password"),
            FieldValidationException => (StatusCodes.Status400BadRequest, "One or more validation errors occurred."),
            CustomerStateException => (StatusCodes.Status409Conflict, "Conflict"),
            CustomerValidationException => (StatusCodes.Status400BadRequest, "Invalid customer details"),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred")
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception while processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = status;

        ProblemDetails problem = exception switch
        {
            FieldValidationException field => new ValidationProblemDetails(
                new Dictionary<string, string[]> { [field.Field] = [field.Message] })
            {
                Status = status,
                Title = title
            },
            // Never leak internal exception messages to clients; the 401 stays generic too.
            UnauthorizedException => new ProblemDetails { Status = status, Title = title },
            _ => new ProblemDetails
            {
                Status = status,
                Title = title,
                Type = exception is CustomerStateException or CustomerConcurrencyException
                    ? "urn:customer-service:customer-conflict"
                    : null,
                // Never leak internal exception messages to clients.
                Detail = status == StatusCodes.Status500InternalServerError ? null : exception.Message
            }
        };

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }
}
