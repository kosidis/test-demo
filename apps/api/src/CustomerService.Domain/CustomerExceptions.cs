namespace CustomerService.Domain;

public class CustomerStateException(string message) : Exception(message);

public class CustomerValidationException(string message) : Exception(message);
