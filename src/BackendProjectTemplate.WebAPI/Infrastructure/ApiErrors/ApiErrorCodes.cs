namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Generic, transport-level <c>code</c> values. Feature-specific codes live next to their feature
/// (for example <c>SubscriptionErrorCodes</c>), and authentication codes in <see cref="AuthenticationErrorCodes"/>.
/// Values are lower snake_case and never change once published; clients branch on these, never on
/// <c>title</c> or <c>detail</c> text.
/// </summary>
public static class ApiErrorCodes
{
    public const string BadRequest = "bad_request";
    public const string ValidationFailed = "validation_failed";
    public const string AuthenticationRequired = "authentication_required";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string NotAcceptable = "not_acceptable";
    public const string Conflict = "conflict";
    public const string PayloadTooLarge = "payload_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string UnprocessableEntity = "unprocessable_entity";
    public const string RateLimited = AuthenticationErrorCodes.RateLimited;
    public const string ClientError = "client_error";
    public const string InternalError = "internal_error";
    public const string ServiceUnavailable = "service_unavailable";
    public const string ServerError = "server_error";

    /// <summary>Request-pipeline code written by <see cref="CurrentActorMiddleware"/>.</summary>
    public const string TenantHeaderRequired = "tenant_header_required";
    public const string TenantAccessDenied = "tenant_access_denied";

    /// <summary>
    /// Generic code for a status. Only framework boundaries that receive an arbitrary status use this (empty
    /// status-code responses and unreadable requests); endpoints always pass an explicit code.
    /// </summary>
    public static string ForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => BadRequest,
        StatusCodes.Status401Unauthorized => AuthenticationRequired,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
        StatusCodes.Status406NotAcceptable => NotAcceptable,
        StatusCodes.Status409Conflict => Conflict,
        StatusCodes.Status413PayloadTooLarge => PayloadTooLarge,
        StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType,
        StatusCodes.Status422UnprocessableEntity => UnprocessableEntity,
        StatusCodes.Status429TooManyRequests => RateLimited,
        StatusCodes.Status500InternalServerError => InternalError,
        StatusCodes.Status503ServiceUnavailable => ServiceUnavailable,
        >= 400 and < 500 => ClientError,
        _ => ServerError
    };
}
