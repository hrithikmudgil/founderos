using Microsoft.AspNetCore.Http;

namespace Founderos.Common.Errors;

/// <summary>
/// An error that is safe to show to the caller. The problem+json handler turns it into a response with
/// <see cref="StatusCode"/>, <see cref="Title"/> and the exception message as <c>detail</c>.
/// </summary>
public class AppException(int statusCode, string title, string? detail = null)
    : Exception(detail ?? title)
{
    /// <summary>HTTP status code of the response.</summary>
    public int StatusCode { get; } = statusCode;

    /// <summary>Short, human-readable summary (problem+json <c>title</c>).</summary>
    public string Title { get; } = title;
}

/// <summary>404: the resource does not exist, or belongs to another tenant.</summary>
public sealed class NotFoundException(string detail)
    : AppException(StatusCodes.Status404NotFound, "Not Found", detail);

/// <summary>409: the request conflicts with the current state (for example a duplicate e-mail).</summary>
public sealed class ConflictException(string detail)
    : AppException(StatusCodes.Status409Conflict, "Conflict", detail);

/// <summary>403: authenticated, but not allowed.</summary>
public sealed class ForbiddenException(string detail)
    : AppException(StatusCodes.Status403Forbidden, "Forbidden", detail);

/// <summary>400 with an <c>errors</c> object: field name to messages.</summary>
public sealed class ValidationException(IDictionary<string, string[]> errors)
    : AppException(StatusCodes.Status400BadRequest, "One or more validation errors occurred.")
{
    /// <summary>Creates the exception for a single field.</summary>
    public ValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] })
    {
    }

    /// <summary>Field name to error messages.</summary>
    public IDictionary<string, string[]> Errors { get; } = errors;
}
