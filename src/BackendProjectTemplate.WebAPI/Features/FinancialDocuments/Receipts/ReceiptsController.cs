using Asp.Versioning;
using BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;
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

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

/// <summary>
/// The authenticated customer's receipts for verified subscription and wallet top-up payments, scoped in the database to
/// billing accounts the stakeholder may access in its own tenant.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[RequireTenantMembership]
[Route(EndpointUrl.Receipts.Route)]
public sealed class ReceiptsController(
    ListReceiptsValidator listValidator,
    ListReceiptsHandler listHandler,
    GetReceiptHandler getHandler,
    RequestFinancialDocumentExportHandler exportHandler,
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
                request.Cursor,
                request.Limit),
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

    [HttpPost("{receiptId:guid}/export")]
    [EnableRateLimiting(RateLimitingPolicyNames.EmailOperationsPolicy)]
    [ProducesResponseType<FinancialDocumentExportAcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<FinancialDocumentExportAcceptedResponse>> Export(
        [FromRoute] Guid receiptId,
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
                ExportType.ReceiptPdf,
                receiptId,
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
                FinancialDocumentErrorCodes.ReceiptNotFound,
                "The receipt was not found."),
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
