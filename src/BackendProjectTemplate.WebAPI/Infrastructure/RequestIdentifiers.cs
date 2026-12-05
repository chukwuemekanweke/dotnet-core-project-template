using System.Diagnostics;
using DomainObservability = BackendProjectTemplate.Domain.Common.Observability.Observability;

namespace BackendProjectTemplate.WebAPI.Infrastructure;

/// <summary>
/// The single source of the request identifiers exposed in API errors and stored on the current actor.
/// <list type="bullet">
/// <item><b>Trace id</b>: the W3C distributed trace id (32 hex characters) of the current <see cref="Activity"/>,
/// searchable in Tempo. Never the full <see cref="Activity.Id"/> and never a substitute value.</item>
/// <item><b>Correlation id</b>: <see cref="HttpContext.TraceIdentifier"/>, the ASP.NET Core request id. Audit rows,
/// outbox messages and the message <c>correlation-id</c> header carry this value.</item>
/// <item><b>Flow id</b>: the business-workflow id from the <c>X-Flow-Id</c> request header when it is well formed,
/// otherwise a new id. Resolved once per request and reused by every caller.</item>
/// </list>
/// </summary>
public static class RequestIdentifiers
{
    public const int MaxFlowIdLength = 128;

    private static readonly object FlowIdItemKey = new();

    /// <summary>The W3C trace id of the current activity, or <c>null</c> when there is no W3C activity.</summary>
    public static string? TraceId() =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : null;

    public static string CorrelationId(HttpContext httpContext)
    {
        if (string.IsNullOrWhiteSpace(httpContext.TraceIdentifier))
        {
            httpContext.TraceIdentifier = Guid.CreateVersion7().ToString("N");
        }

        return httpContext.TraceIdentifier;
    }

    /// <summary>
    /// Returns the request's flow id, resolving it on first use. An incoming <c>X-Flow-Id</c> is accepted only when
    /// it is a single value of at most <see cref="MaxFlowIdLength"/> characters from <c>[A-Za-z0-9._:-]</c>; anything
    /// else is replaced with a new UUIDv7, because the value is echoed in a response header, written to logs, audit
    /// rows and message payloads. It is observability metadata, never a credential.
    /// </summary>
    public static string FlowId(HttpContext httpContext)
    {
        if (httpContext.Items.TryGetValue(FlowIdItemKey, out var cached) && cached is string cachedFlowId)
        {
            return cachedFlowId;
        }

        var incoming = httpContext.Request.Headers[DomainObservability.FlowIdHeaderName];
        var flowId = incoming.Count == 1 && IsValidFlowId(incoming[0])
            ? incoming[0]!
            : Guid.CreateVersion7().ToString("N");

        httpContext.Items[FlowIdItemKey] = flowId;
        return flowId;
    }

    public static bool IsValidFlowId(string? flowId) =>
        !string.IsNullOrEmpty(flowId)
        && flowId.Length <= MaxFlowIdLength
        && flowId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or ':');
}
