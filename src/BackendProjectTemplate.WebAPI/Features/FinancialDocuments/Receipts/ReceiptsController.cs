using Asp.Versioning;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

/// <summary>
/// The authenticated customer's receipts for verified subscription and wallet top-up payments, scoped in the database to
/// billing accounts the stakeholder may access in its own tenant.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[Route(EndpointUrl.Receipts.Route)]
public sealed class ReceiptsController(
    ListReceiptsValidator listValidator,
    ListReceiptsHandler listHandler,
    GetReceiptHandler getHandler,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ListReceiptsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ListReceiptsResponse>> List(
        [FromQuery] ListReceiptsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listHandler.HandleAsync(
            new ListReceiptsCommand(
                ActorContext.FromCurrentActor(currentActor),
                StrictEnumParser.ParseOptional<BillingAccountOwnerType>(request.BillingAccountOwnerType),
                StrictEnumParser.ParseOptional<ReceiptSource>(request.Source),
                request.IssuedFromUtc,
                request.IssuedToUtc,
                request.Page,
                request.PageSize),
            cancellationToken));
    }

    [HttpGet("{receiptId:guid}")]
    [ProducesResponseType<ReceiptDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReceiptDetailResponse>> Get(
        [FromRoute] Guid receiptId,
        CancellationToken cancellationToken)
    {
        var result = await getHandler.HandleAsync(
            new GetReceiptCommand(receiptId, ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.ReceiptNotFound, "The receipt was not found.")
            : Ok(result);
    }
}
