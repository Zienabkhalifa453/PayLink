namespace PayLink.SharedKernel.Results;

/// <summary>
/// A business failure that is expected and shown to the caller, e.g. INSUFFICIENT_FUNDS.
/// <paramref name="Code"/> is stable and machine-readable (clients and tests check it);
/// <paramref name="Message"/> is the clear reason a customer or support employee reads (FR-18);
/// <paramref name="Kind"/> says which HTTP status the API answers with.
/// </summary>
public sealed record Error(string Code, string Message, ErrorKind Kind = ErrorKind.Rule)
{
    /// <summary>The "no error" value carried by a successful result.</summary>
    public static readonly Error None = new(string.Empty, string.Empty);

    /// <summary>The request itself is malformed, e.g. a required field is missing (400).</summary>
    public static Error Validation(string message) => new("VALIDATION_ERROR", message, ErrorKind.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorKind.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorKind.Conflict);

    /// <summary>The caller is known but may not do this, e.g. read another customer's wallet (D-21).</summary>
    public static Error Forbidden(string message = "You are not allowed to do this.") =>
        new("FORBIDDEN", message, ErrorKind.Forbidden);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorKind.Unauthorized);

    /// <summary>Something PayLink depends on did not answer, e.g. BILLER_UNAVAILABLE (503).</summary>
    public static Error Unavailable(string code, string message) => new(code, message, ErrorKind.Unavailable);
}

/// <summary>The family of an <see cref="Error"/>; the API maps each to one HTTP status.</summary>
public enum ErrorKind
{
    /// <summary>A business rule said no, e.g. INSUFFICIENT_FUNDS (422).</summary>
    Rule,

    /// <summary>400.</summary>
    Validation,

    /// <summary>404.</summary>
    NotFound,

    /// <summary>The request clashes with the current state, e.g. PHONE_ALREADY_REGISTERED (409).</summary>
    Conflict,

    /// <summary>403.</summary>
    Forbidden,

    /// <summary>401.</summary>
    Unauthorized,

    /// <summary>A system PayLink depends on did not answer in time (503).</summary>
    Unavailable,
}
