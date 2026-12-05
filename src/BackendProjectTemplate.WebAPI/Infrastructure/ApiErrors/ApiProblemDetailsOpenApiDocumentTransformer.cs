using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Publishes the API problem contract as the <c>ApiProblemDetails</c> component schema. Every documented error
/// response (4xx/5xx) of an operation is rewritten to <c>application/problem+json</c> with that schema, replacing the
/// framework <c>ProblemDetails</c> schema it would otherwise advertise, and a <c>default</c> response is added for
/// undocumented statuses. Provider webhook receivers are skipped: they answer providers with plain-text bodies and
/// declare those explicitly.
/// </summary>
public sealed class ApiProblemDetailsOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public const string SchemaName = "ApiProblemDetails";
    private const string DefaultResponseKey = "default";

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        document.Components.Schemas[SchemaName] = CreateSchema();

        foreach (var (path, pathItem) in document.Paths)
        {
            if (path.Contains("/webhooks", StringComparison.OrdinalIgnoreCase) || pathItem.Operations is null)
            {
                continue;
            }

            foreach (var operation in pathItem.Operations.Values)
            {
                operation.Responses ??= new OpenApiResponses();
                foreach (var (statusCode, response) in operation.Responses.ToArray())
                {
                    if (int.TryParse(statusCode, out var status) && status >= StatusCodes.Status400BadRequest)
                    {
                        operation.Responses[statusCode] = CreateResponse(document, response.Description ?? "Error");
                    }
                }

                operation.Responses.TryAdd(
                    DefaultResponseKey,
                    CreateResponse(document, "Error. Branch on `code`, then on the HTTP status."));
            }
        }

        return Task.CompletedTask;
    }

    private static OpenApiResponse CreateResponse(OpenApiDocument document, string description) => new()
    {
        Description = description,
        Content = new Dictionary<string, OpenApiMediaType>
        {
            [ApiProblem.ContentType] = new() { Schema = new OpenApiSchemaReference(SchemaName, document) }
        }
    };

    private static OpenApiSchema CreateSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Description = "RFC 9457 problem details with the API's stable machine-readable extensions.",
        Required = new HashSet<string> { "status", "title", "code", "correlationId", "flowId" },
        AdditionalPropertiesAllowed = true,
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["type"] = String("RFC 9110 status reference when one exists; otherwise omitted (about:blank). Not a documentation link."),
            ["title"] = String("Short human-readable summary. Do not parse."),
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Description = "HTTP status code; always equals the response status." },
            ["detail"] = String("Safe human-readable explanation. Do not parse."),
            ["code"] = String("Stable lower snake_case error code. Branch on this; unknown codes fall back to the HTTP status."),
            ["traceId"] = String("W3C distributed trace id (32 hex characters) for locating the trace in Tempo. Omitted when no trace is active."),
            ["correlationId"] = String("Request id (ASP.NET Core TraceIdentifier) recorded on audit rows and outbox messages."),
            ["flowId"] = String("Business workflow id; the X-Flow-Id request value when valid, otherwise generated. Also returned in the X-Flow-Id response header."),
            ["errors"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "Field validation messages keyed by field name; present when code is validation_failed.",
                AdditionalProperties = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    Items = new OpenApiSchema { Type = JsonSchemaType.String }
                }
            }
        }
    };

    private static OpenApiSchema String(string description) =>
        new() { Type = JsonSchemaType.String, Description = description };
}
