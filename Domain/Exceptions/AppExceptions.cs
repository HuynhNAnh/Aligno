namespace Aligno.Domain.Exceptions;

public class DomainException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public string Title { get; }
    public object? Details { get; }

    public DomainException(
        string message,
        string errorCode,
        int statusCode = 400,
        string? title = null,
        object? details = null) : base(message)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
        Title = title ?? "Business rule violation";
        Details = details;
    }
}

public class ValidationAppException : DomainException
{
    public ValidationAppException(string message, string errorCode = "ERR_VALIDATION_FAILED", object? details = null)
        : base(message, errorCode, 400, "Validation failed", details)
    {
    }
}

public class UnauthorizedAppException : DomainException
{
    public UnauthorizedAppException(string message, string errorCode = "ERR_UNAUTHORIZED")
        : base(message, errorCode, 401, "Unauthorized")
    {
    }
}

public class ForbiddenException : DomainException
{
    public ForbiddenException(string message, string errorCode = "ERR_FORBIDDEN")
        : base(message, errorCode, 403, "Forbidden")
    {
    }
}

public class NotFoundException : DomainException
{
    public NotFoundException(string message, string errorCode = "ERR_NOT_FOUND")
        : base(message, errorCode, 404, "Resource not found")
    {
    }
}

public class ConflictException : DomainException
{
    public ConflictException(string message, string errorCode = "ERR_CONFLICT", object? details = null)
        : base(message, errorCode, 409, "Conflict", details)
    {
    }
}
