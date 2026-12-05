namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Stable, machine-readable <c>code</c> values for problem responses that are not covered by
/// <see cref="AuthenticationErrorCodes"/>. Values are lower snake_case and never change once published;
/// clients branch on these, never on <c>title</c> or <c>detail</c> text.
/// </summary>
public static class ApiErrorCodes
{
    // Generic codes, selected from the HTTP status when an endpoint does not set a specific code.
    public const string BadRequest = "bad_request";
    public const string ValidationFailed = "validation_failed";
    public const string AuthenticationRequired = "authentication_required";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string NotAcceptable = "not_acceptable";
    public const string Conflict = "conflict";
    public const string Gone = "gone";
    public const string PayloadTooLarge = "payload_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string UnprocessableEntity = "unprocessable_entity";
    public const string Locked = "locked";
    public const string RateLimited = AuthenticationErrorCodes.RateLimited;
    public const string ClientError = "client_error";
    public const string InternalError = "internal_error";
    public const string ServiceUnavailable = "service_unavailable";
    public const string ServerError = "server_error";

    // Specific codes for explicit, documented cases.
    public const string InvalidAccessToken = "invalid_access_token";
    public const string SessionInactive = "session_inactive";
    public const string TenantHeaderRequired = "tenant_header_required";
    public const string SubscriptionPlanCodeConflict = "subscription_plan_code_conflict";
    public const string CurrencyNotFound = "currency_not_found";

    /// <summary>
    /// Resolves the generic code for a status. A 400 or 422 problem that carries field errors is a
    /// validation failure; every other status maps to its transport-level class.
    /// </summary>
    public static string ForStatus(int statusCode, bool hasValidationErrors = false) => statusCode switch
    {
        StatusCodes.Status400BadRequest or StatusCodes.Status422UnprocessableEntity when hasValidationErrors => ValidationFailed,
        StatusCodes.Status400BadRequest => BadRequest,
        StatusCodes.Status401Unauthorized => AuthenticationRequired,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
        StatusCodes.Status406NotAcceptable => NotAcceptable,
        StatusCodes.Status409Conflict => Conflict,
        StatusCodes.Status410Gone => Gone,
        StatusCodes.Status413PayloadTooLarge => PayloadTooLarge,
        StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType,
        StatusCodes.Status422UnprocessableEntity => UnprocessableEntity,
        StatusCodes.Status423Locked => Locked,
        StatusCodes.Status429TooManyRequests => RateLimited,
        StatusCodes.Status500InternalServerError => InternalError,
        StatusCodes.Status503ServiceUnavailable => ServiceUnavailable,
        >= 400 and < 500 => ClientError,
        _ => ServerError
    };
}
