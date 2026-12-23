using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Mvc.Controllers;
using System.Security.Claims;
using DomainObservability = BackendProjectTemplate.Domain.Common.Observability.Observability;

namespace BackendProjectTemplate.WebAPI.Infrastructure;

public sealed class CurrentActorMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentActorAccessor currentActorAccessor,
        IStakeholderReadModelRepository stakeholderReadModelRepository,
        ICustomTelemetryContext customTelemetryContext)
    {
        // Resolved before any check so early failures expose, log and return the same identifiers.
        var correlationId = RequestIdentifiers.CorrelationId(context);
        var flowId = RequestIdentifiers.FlowId(context);
        customTelemetryContext
            .SetProperty(DomainObservability.PropertyNames.Common.CorrelationId, correlationId)
            .SetProperty(DomainObservability.PropertyNames.Common.FlowId, flowId);

        // OnStarting, because the exception handler clears response headers before writing its problem body.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[DomainObservability.FlowIdHeaderName] = flowId;
            return Task.CompletedTask;
        });

        Guid? tenantId = null;
        if (Guid.TryParse(context.Request.Headers["X-Tenant-Id"], out var parsedTenantId))
        {
            tenantId = parsedTenantId;
        }

        if (RequiresTenant(context) && !tenantId.HasValue)
        {
            await ApiProblem.WriteAsync(
                context,
                ApiProblem.Create(
                    context,
                    StatusCodes.Status400BadRequest,
                    ApiErrorCodes.TenantHeaderRequired,
                    "The X-Tenant-Id header is required.",
                    "Missing tenant identifier"));
            return;
        }

        if (tenantId.HasValue && RequiresTenantMembership(context) && context.User.Identity?.IsAuthenticated == true)
        {
            var member = await ResolveAuthenticatedStakeholderAsync(
                context,
                stakeholderReadModelRepository,
                context.RequestAborted);
            if (member is null || member.TenantId != tenantId.Value)
            {
                await ApiProblem.WriteAsync(
                    context,
                    ApiProblem.Create(
                        context,
                        StatusCodes.Status403Forbidden,
                        ApiErrorCodes.TenantAccessDenied,
                        "The authenticated stakeholder does not have access to the requested tenant."));
                return;
            }
        }

        var actorId = await ResolveActorIdAsync(context, stakeholderReadModelRepository);
        currentActorAccessor.Set(actorId, tenantId, correlationId, flowId);
        await next(context);
    }

    /// <summary>
    /// Only matched controller actions need a tenant. Unknown routes (no endpoint) and unsupported methods (the
    /// routing 405 endpoint has no action) pass through, so they surface as 404/405 instead of a tenant error.
    /// </summary>
    private static bool RequiresTenant(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not null
        && !IsExcludedFromTenantCheck(context.Request.Path);

    private static bool RequiresTenantMembership(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<RequireTenantMembershipAttribute>() is not null;

    private static bool IsExcludedFromTenantCheck(PathString path)
    {
        return path.StartsWithSegments("/health")
            || path.StartsWithSegments("/metrics")
            || path.StartsWithSegments("/openapi")
            || path.StartsWithSegments("/scalar")
            || path == "/"
            || path.StartsWithSegments("/api/v1/payments/webhooks")
            || path.StartsWithSegments("/api/v1/webhooks")
            || path.StartsWithSegments("/api/v1/email-notifications/webhooks");
    }

    private static async Task<string> ResolveActorIdAsync(
        HttpContext context,
        IStakeholderReadModelRepository stakeholderReadModelRepository)
    {
        var stakeholderId = context.User.FindFirstValue(CustomClaimTypes.StakeholderId);
        if (Guid.TryParse(stakeholderId, out var parsedStakeholderId))
        {
            return parsedStakeholderId.ToString();
        }

        var appUserId =
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.User.FindFirstValue("sub");
        if (Guid.TryParse(appUserId, out var parsedAppUserId))
        {
            var stakeholder = await stakeholderReadModelRepository.GetByAppUserIdAsync(parsedAppUserId, context.RequestAborted);
            if (stakeholder is not null)
            {
                return stakeholder.StakeholderId.ToString();
            }
        }

        return (context.User.Identity?.IsAuthenticated == true ? context.User.Identity.Name : null)
            ?? "anonymous";
    }

    private static async Task<StakeholderReadModel?> ResolveAuthenticatedStakeholderAsync(
        HttpContext context,
        IStakeholderReadModelRepository stakeholderReadModelRepository,
        CancellationToken cancellationToken)
    {
        if (Guid.TryParse(context.User.FindFirstValue(CustomClaimTypes.StakeholderId), out var stakeholderId))
        {
            return await stakeholderReadModelRepository.GetByStakeholderIdAsync(stakeholderId, cancellationToken);
        }

        var appUserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub");
        return Guid.TryParse(appUserId, out var parsedAppUserId)
            ? await stakeholderReadModelRepository.GetByAppUserIdAsync(parsedAppUserId, cancellationToken)
            : null;
    }
}
