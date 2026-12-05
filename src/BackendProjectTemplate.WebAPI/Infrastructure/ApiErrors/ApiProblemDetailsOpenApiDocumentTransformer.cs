using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Publishes the API problem contract as the <c>ApiProblemDetails</c> component schema and documents it as the
/// <c>default</c> (any other status) <c>application/problem+json</c> response of every operation. Provider webhook
/// receivers are skipped because they intentionally answer providers with plain bodies.
/// </summary>
public sealed class ApiProblemDetailsOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public const string SchemaName = "ApiProblemDetails";
    private const string ProblemJsonContentType = "application/problem+json";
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
                operation.Responses.TryAdd(DefaultResponseKey, new OpenApiResponse
                {
                    Description = "Error. The body is an RFC 9457 problem; branch on `code`, then on the HTTP status.",
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        [ProblemJsonContentType] = new()
                        {
                            Schema = new OpenApiSchemaReference(SchemaName, document)
                        }
                    }
                });
            }
        }

        return Task.CompletedTask;
    }

    private static OpenApiSchema CreateSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Description = "RFC 9457 problem details with the API's stable machine-readable extensions.",
        Required = new HashSet<string> { "status", "title", "code" },
        AdditionalPropertiesAllowed = true,
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["type"] = String("RFC 9110 status reference when one exists; otherwise omitted (about:blank). Not a documentation link."),
            ["title"] = String("Short human-readable summary. Do not parse."),
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Description = "HTTP status code." },
            ["detail"] = String("Safe human-readable explanation. Do not parse."),
            ["code"] = String("Stable lower snake_case error code; see docs/architecture/api-error-contract.md."),
            ["traceId"] = String("W3C trace context id of the request (falls back to the request id)."),
            ["correlationId"] = String("Request correlation id recorded on audit rows and outbox messages."),
            ["errors"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "Field validation messages keyed by field name; present on validation_failed.",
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
