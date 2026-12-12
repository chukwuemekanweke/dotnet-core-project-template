using Asp.Versioning;
using BackendProjectTemplate.Application.Payments.Features.InitiatePayment;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Payments.InitiatePayment;

[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[Route(EndpointUrl.Payments.Route)]
public sealed class PaymentsController(
    InitiatePaymentHandler handler,
    InitiatePaymentValidator validator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost("initiate")]
    [ProducesResponseType<InitiatePaymentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<InitiatePaymentResponse>> Handle(
        [FromBody] InitiatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        _ = Enum.TryParse<PaymentIntent>(request.PaymentIntent, true, out var paymentIntent);

        InitiatePaymentResult result;
        try
        {
            result = await handler.HandleAsync(
                new InitiatePaymentCommand(
                    request.Amount,
                    request.CurrencyId,
                    paymentIntent,
                    request.PaymentProviderId,
                    ActorContext.FromCurrentActor(currentActor)),
                cancellationToken);
        }
        catch (UnsupportedMonetaryAmountException exception)
        {
            // Precision depends on the resolved currency, so it can only be checked after the request validator.
            return ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]> { [nameof(request.Amount)] = [exception.Message] });
        }

        return Ok(new InitiatePaymentResponse(
            result.MerchantReference,
            result.PaymentStatus.ToString(),
            result.PaymentProviderId,
            result.PaymentProviderName,
            result.ExpiresAtUtc,
            result.PaymentMethodType.ToString(),
            result.InstructionFields));
    }
}
