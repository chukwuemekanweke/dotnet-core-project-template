using Asp.Versioning;
using BackendProjectTemplate.Application.Subscriptions.Features.CancelSubscriptionAtPeriodEnd;
using BackendProjectTemplate.Application.Subscriptions.Features.GetBillingHistory;
using BackendProjectTemplate.Application.Subscriptions.Features.GetCurrentSubscription;
using BackendProjectTemplate.Application.Subscriptions.Features.GetSubscriptionPurchaseStatus;
using BackendProjectTemplate.Application.Subscriptions.Features.PurchaseSubscription;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Exceptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.Subscriptions;

[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[RequireTenantMembership]
[Route(EndpointUrl.Subscriptions.Route)]
public sealed class SubscriptionsController(
    PurchaseSubscriptionHandler purchaseHandler,
    GetCurrentSubscriptionHandler currentHandler,
    GetSubscriptionPurchaseStatusHandler purchaseStatusHandler,
    GetBillingHistoryHandler billingHistoryHandler,
    CancelSubscriptionAtPeriodEndHandler cancellationHandler,
    PurchaseSubscriptionValidator purchaseValidator,
    SubscriptionOwnerValidator ownerValidator,
    BillingHistoryValidator billingHistoryValidator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost("purchases")]
    [ProducesResponseType<PurchaseSubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PurchaseSubscriptionResponse>> Purchase(
        [FromBody] PurchaseSubscriptionRequest request,
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        var validation = await purchaseValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        if (idempotencyKey == Guid.Empty)
        {
            return ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]> { ["Idempotency-Key"] = ["A non-empty Idempotency-Key header is required."] });
        }

        _ = Enum.TryParse<BillingAccountOwnerType>(request.BillingAccountOwnerType, true, out var ownerType);
        PurchaseSubscriptionResult result;
        try
        {
            result = await purchaseHandler.HandleAsync(
                new PurchaseSubscriptionCommand(
                    request.PlanId,
                    StrictEnumParser.Parse<BillingInterval>(request.BillingInterval),
                    request.PaymentProviderId,
                    ownerType,
                    request.AutoRenew,
                    idempotencyKey,
                    ActorContext.FromCurrentActor(currentActor)),
                cancellationToken);
        }
        catch (SubscriptionEntitlementConflictException)
        {
            return ApiProblem.Conflict(
                HttpContext,
                SubscriptionErrorCodes.EntitlementConflict,
                "The billing account already holds or has reserved a subscription entitlement.");
        }
        catch (SubscriptionPurchaseIdempotencyKeyReusedException)
        {
            return ApiProblem.Conflict(
                HttpContext,
                SubscriptionErrorCodes.IdempotencyKeyReused,
                "The idempotency key was already used for a different subscription purchase request.");
        }

        return Ok(new PurchaseSubscriptionResponse(
            result.SubscriptionId,
            result.PurchaseId,
            result.MerchantReference,
            result.PaymentStatus.ToString(),
            result.PaymentProviderId,
            result.PaymentProviderName,
            result.ExpiresAtUtc,
            // A replayed purchase whose payment the provider never accepted has no method type yet.
            Enum.IsDefined(result.PaymentMethodType) ? result.PaymentMethodType.ToString() : null,
            result.InstructionFields));
    }

    [HttpGet("purchases/{purchaseId:guid}")]
    [ProducesResponseType<GetSubscriptionPurchaseStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GetSubscriptionPurchaseStatusResponse>> GetPurchaseStatus(
        [FromRoute] Guid purchaseId,
        [FromQuery] SubscriptionOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ownerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        _ = Enum.TryParse<BillingAccountOwnerType>(request.BillingAccountOwnerType, true, out var ownerType);
        var result = await purchaseStatusHandler.HandleAsync(
            new GetSubscriptionPurchaseStatusCommand(
                purchaseId,
                ownerType,
                ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, SubscriptionErrorCodes.SubscriptionPurchaseNotFound, "The subscription purchase was not found.")
            : Ok(result);
    }

    [HttpGet("billing-history")]
    [ProducesResponseType<GetBillingHistoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<GetBillingHistoryResponse>> GetBillingHistory(
        [FromQuery] BillingHistoryRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await billingHistoryValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        _ = Enum.TryParse<BillingAccountOwnerType>(request.BillingAccountOwnerType, true, out var ownerType);
        return Ok(await billingHistoryHandler.HandleAsync(
            new GetBillingHistoryCommand(
                ownerType,
                request.Cursor,
                request.Limit,
                ActorContext.FromCurrentActor(currentActor)),
            cancellationToken));
    }

    [HttpGet("current")]
    [ProducesResponseType<GetCurrentSubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GetCurrentSubscriptionResponse>> GetCurrent(
        [FromQuery] SubscriptionOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ownerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        _ = Enum.TryParse<BillingAccountOwnerType>(request.BillingAccountOwnerType, true, out var ownerType);
        var result = await currentHandler.HandleAsync(
            new GetCurrentSubscriptionCommand(ownerType, ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, SubscriptionErrorCodes.SubscriptionNotFound, "No current subscription was found.")
            : Ok(result);
    }

    [HttpPost("current/cancellation-at-period-end")]
    [ProducesResponseType<CancelSubscriptionAtPeriodEndResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CancelSubscriptionAtPeriodEndResult>> ScheduleCancellation(
        [FromBody] SubscriptionOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ownerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        _ = Enum.TryParse<BillingAccountOwnerType>(request.BillingAccountOwnerType, true, out var ownerType);
        var result = await cancellationHandler.HandleAsync(
            new CancelSubscriptionAtPeriodEndCommand(ownerType, ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);
        return result.Found
            ? Ok(result)
            : ApiProblem.NotFound(HttpContext, SubscriptionErrorCodes.SubscriptionNotFound, "No current subscription was found.");
    }
}
