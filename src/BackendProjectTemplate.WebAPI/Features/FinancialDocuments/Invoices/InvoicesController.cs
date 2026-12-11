using Asp.Versioning;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;

/// <summary>
/// The authenticated customer's issued invoices. Access is limited, in the database query, to billing accounts the
/// stakeholder may access in its own tenant; an inaccessible invoice is reported exactly like a missing one.
/// Customer-initiated invoice payment is not offered: see <c>payment.availability</c>.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[Route(EndpointUrl.Invoices.Route)]
public sealed class InvoicesController(
    ListInvoicesValidator listValidator,
    ListInvoicesHandler listHandler,
    GetInvoiceHandler getHandler,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ListInvoicesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ListInvoicesResponse>> List(
        [FromQuery] ListInvoicesRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listHandler.HandleAsync(
            new ListInvoicesCommand(
                ActorContext.FromCurrentActor(currentActor),
                StrictEnumParser.ParseOptional<BillingAccountOwnerType>(request.BillingAccountOwnerType),
                StrictEnumParser.ParseOptional<InvoiceDisplayStatus>(request.Status),
                request.IssuedFromUtc,
                request.IssuedToUtc,
                request.Page,
                request.PageSize),
            cancellationToken));
    }

    [HttpGet("{invoiceId:guid}")]
    [ProducesResponseType<InvoiceDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InvoiceDetailResponse>> Get(
        [FromRoute] Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var result = await getHandler.HandleAsync(
            new GetInvoiceCommand(invoiceId, ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.InvoiceNotFound, "The invoice was not found.")
            : Ok(result);
    }
}
