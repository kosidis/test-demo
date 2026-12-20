namespace CustomerService.Application.Errors;

public class NotFoundException(string message) : Exception(message);

public class ConflictException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    public static ConflictException DuplicateEmail(string email, Exception? innerException = null) =>
        new($"A customer with email '{email}' already exists.", innerException);
}

public class CustomerConcurrencyException(Exception innerException)
    : ConflictException("The customer was changed by another request. Reload and try again.", innerException);


public class UnauthorizedException(string message) : Exception(message);

public class FieldValidationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
