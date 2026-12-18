namespace PayLink.Api.Accounts;

// Thrown by the Accounts services. The endpoints turn each one into an HTTP status.
public class AccountValidationException : Exception
{
    public IReadOnlyDictionary<string, string> Errors { get; }

    public AccountValidationException(IDictionary<string, string> errors) : base("Validation failed.")
        => Errors = new Dictionary<string, string>(errors);

    public AccountValidationException(string field, string message)
        : this(new Dictionary<string, string> { [field] = message }) { }
}

public class AccountNotFoundException(string message) : Exception(message);      // 404
public class AccountConflictException(string message) : Exception(message);      // 409
public class AccountForbiddenException(string message) : Exception(message);     // 403