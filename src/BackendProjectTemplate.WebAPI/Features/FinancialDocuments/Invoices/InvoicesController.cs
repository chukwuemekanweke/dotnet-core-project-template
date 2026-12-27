using Asp.Versioning;
using BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;

/// <summary>
/// The authenticated customer's issued invoices. Access is limited, in the database query, to billing accounts the
/// stakeholder may access in its own tenant; an inaccessible invoice is reported exactly like a missing one.
/// Customer-initiated invoice payment is not offered: see <c>payment.availability</c>.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[RequireTenantMembership]
[Route(EndpointUrl.Invoices.Route)]
public sealed class InvoicesController(
    ListInvoicesValidator listValidator,
    ListInvoicesHandler listHandler,
    GetInvoiceHandler getHandler,
    RequestFinancialDocumentExportHandler exportHandler,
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
                request.Cursor,
                request.Limit),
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

    [HttpPost("{invoiceId:guid}/export")]
    [EnableRateLimiting(RateLimitingPolicyNames.EmailOperationsPolicy)]
    [ProducesResponseType<FinancialDocumentExportAcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<FinancialDocumentExportAcceptedResponse>> Export(
        [FromRoute] Guid invoiceId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKeyHeader,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(idempotencyKeyHeader, out var idempotencyKey) || idempotencyKey == Guid.Empty)
        {
            return ApiProblem.BadRequest(
                HttpContext,
                FinancialDocumentErrorCodes.ExportIdempotencyKeyInvalid,
                "A non-empty UUID Idempotency-Key header is required.");
        }

        var result = await exportHandler.HandleAsync(
            new RequestFinancialDocumentExportCommand(
                idempotencyKey,
                ExportType.InvoicePdf,
                invoiceId,
                FinancialDocumentExportAccessContext.Customer),
            cancellationToken);
        return result.RequestStatus switch
        {
            RequestFinancialDocumentExportStatus.Accepted => AcceptedAtRoute(
                "GetExport",
                new { version = "1.0", exportId = result.ExportId!.Value },
                new FinancialDocumentExportAcceptedResponse(result.ExportId.Value, result.Status!.Value)),
            RequestFinancialDocumentExportStatus.NotFound => ApiProblem.NotFound(
                HttpContext,
                FinancialDocumentErrorCodes.InvoiceNotFound,
                "The invoice was not found."),
            RequestFinancialDocumentExportStatus.VerifiedEmailRequired => ApiProblem.UnprocessableEntity(
                HttpContext,
                FinancialDocumentErrorCodes.ExportVerifiedEmailRequired,
                "A verified email address is required to receive an export."),
            RequestFinancialDocumentExportStatus.IdempotencyKeyReused => ApiProblem.Conflict(
                HttpContext,
                FinancialDocumentErrorCodes.ExportIdempotencyKeyReused,
                "The idempotency key was already used for a different export request."),
            _ => ApiProblem.Forbidden(
                HttpContext,
                FinancialDocumentErrorCodes.ExportForbidden,
                "The export is no longer authorized.")
        };
    }
}
