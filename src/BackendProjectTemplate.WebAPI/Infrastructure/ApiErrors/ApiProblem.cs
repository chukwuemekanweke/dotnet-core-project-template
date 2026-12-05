namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Helpers for attaching a specific <see cref="ApiErrorCodes"/> value to an MVC <c>Problem(...)</c> result.
/// Endpoints that do not need a specific code just call <c>Problem(...)</c>; the generic code is added centrally.
/// </summary>
public static class ApiProblem
{
    public static IDictionary<string, object?> Code(string code) =>
        new Dictionary<string, object?> { [ApiProblemDetailsEnricher.CodeExtension] = code };
}
