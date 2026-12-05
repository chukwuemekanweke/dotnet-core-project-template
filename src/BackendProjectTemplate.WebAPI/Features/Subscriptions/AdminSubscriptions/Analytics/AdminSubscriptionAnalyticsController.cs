using Asp.Versioning;
using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsPlans;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsRenewals;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsStatuses;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsSummary;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsTimeline;
using BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsRenewals;
using BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsSubscriptions;
using BackendProjectTemplate.Domain.Common.Analytics;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;

/// <summary>
/// Aggregate subscription analytics (<c>subscriptions.analytics.read</c>) and their drill-downs. A drill-down
/// lists individual customer records, so it additionally requires <c>subscriptions.read</c>: aggregate access
/// alone never exposes records.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route(EndpointUrl.AdminSubscriptionAnalytics.Route)]
[Authorize(Policy = PermissionPolicyNames.SubscriptionAnalyticsRead)]
public sealed class AdminSubscriptionAnalyticsController(
    AdminSubscriptionAnalyticsValidator validator,
    AdminSubscriptionAnalyticsTimelineValidator timelineValidator,
    GetAdminSubscriptionAnalyticsSummaryHandler summaryHandler,
    GetAdminSubscriptionAnalyticsTimelineHandler timelineHandler,
    GetAdminSubscriptionAnalyticsRenewalsHandler renewalsHandler,
    GetAdminSubscriptionAnalyticsPlansHandler plansHandler,
    GetAdminSubscriptionAnalyticsStatusesHandler statusesHandler,
    AdminSubscriptionAnalyticsSubscriptionsValidator subscriptionsValidator,
    ListAdminSubscriptionAnalyticsSubscriptionsHandler subscriptionsHandler,
    AdminSubscriptionAnalyticsRenewalRecordsValidator renewalRecordsValidator,
    ListAdminSubscriptionAnalyticsRenewalsHandler renewalRecordsHandler) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType<SubscriptionAnalyticsSummaryResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<SubscriptionAnalyticsSummaryResponse>> Summary(
        [FromQuery] AdminSubscriptionAnalyticsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(request, summaryHandler.HandleAsync, cancellationToken);

    [HttpGet("timeline")]
    [ProducesResponseType<SubscriptionAnalyticsTimelineResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SubscriptionAnalyticsTimelineResponse>> Timeline(
        [FromQuery] AdminSubscriptionAnalyticsTimelineRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await timelineValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        return Ok(await timelineHandler.HandleAsync(
            ToQuery(request),
            StrictEnumParser.Parse<Interval>(request.Interval),
            cancellationToken));
    }

    [HttpGet("renewals")]
    [ProducesResponseType<SubscriptionAnalyticsRenewalsResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<SubscriptionAnalyticsRenewalsResponse>> Renewals(
        [FromQuery] AdminSubscriptionAnalyticsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(request, renewalsHandler.HandleAsync, cancellationToken);

    [HttpGet("plans")]
    [ProducesResponseType<SubscriptionAnalyticsPlansResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<SubscriptionAnalyticsPlansResponse>> Plans(
        [FromQuery] AdminSubscriptionAnalyticsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(request, plansHandler.HandleAsync, cancellationToken);

    [HttpGet("statuses")]
    [ProducesResponseType<SubscriptionAnalyticsStatusesResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<SubscriptionAnalyticsStatusesResponse>> Statuses(
        [FromQuery] AdminSubscriptionAnalyticsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(request, statusesHandler.HandleAsync, cancellationToken);

    [HttpGet("subscriptions")]
    [Authorize(Policy = PermissionPolicyNames.SubscriptionsRead)]
    [ProducesResponseType<SubscriptionAnalyticsSubscriptionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SubscriptionAnalyticsSubscriptionsResponse>> Subscriptions(
        [FromQuery] AdminSubscriptionAnalyticsSubscriptionsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await subscriptionsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        return Ok(await subscriptionsHandler.HandleAsync(
            new ListAdminSubscriptionAnalyticsSubscriptionsQuery(
                ToQuery(request),
                StrictEnumParser.Parse<SubscriptionAnalyticsMetric>(request.Metric),
                StrictEnumParser.ParseOptional<SubscriptionStatus>(request.Status),
                request.Cursor,
                request.Limit),
            cancellationToken));
    }

    [HttpGet("renewal-records")]
    [Authorize(Policy = PermissionPolicyNames.SubscriptionsRead)]
    [ProducesResponseType<SubscriptionAnalyticsRenewalRecordsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SubscriptionAnalyticsRenewalRecordsResponse>> RenewalRecords(
        [FromQuery] AdminSubscriptionAnalyticsRenewalRecordsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await renewalRecordsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        return Ok(await renewalRecordsHandler.HandleAsync(
            new ListAdminSubscriptionAnalyticsRenewalsQuery(
                ToQuery(request),
                StrictEnumParser.Parse<SubscriptionAnalyticsRenewalOutcome>(request.Outcome),
                request.Cursor,
                request.Limit),
            cancellationToken));
    }

    private async Task<ActionResult<T>> ExecuteAsync<T>(
        AdminSubscriptionAnalyticsRequest request,
        Func<SubscriptionAnalyticsQuery, CancellationToken, Task<T>> handler,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        return Ok(await handler(ToQuery(request), cancellationToken));
    }

    private static SubscriptionAnalyticsQuery ToQuery(AdminSubscriptionAnalyticsRequest request) => new(
        request.From,
        request.To,
        request.PlanId,
        StrictEnumParser.ParseOptional<BillingAccountOwnerType>(request.OwnerType),
        request.TenantId,
        request.CurrencyId);
}
