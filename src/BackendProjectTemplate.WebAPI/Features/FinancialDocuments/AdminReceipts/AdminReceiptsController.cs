using Asp.Versioning;
using BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;

/// <summary>
/// Cross-tenant, read-only receipt administration. Requires an active session and <c>financial-documents.read</c>;
/// <c>tenantId</c> narrows results but never grants access.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = PermissionPolicyNames.FinancialDocumentsRead)]
[Route(EndpointUrl.AdminReceipts.Route)]
public sealed class AdminReceiptsController(
    ListAdminReceiptsValidator listValidator,
    ListAdminReceiptsHandler listHandler,
    GetAdminReceiptHandler getHandler,
    RequestFinancialDocumentExportHandler exportHandler) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ListAdminReceiptsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ListAdminReceiptsResponse>> List(
        [FromQuery] ListAdminReceiptsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listHandler.HandleAsync(
            new ListAdminReceiptsCommand(
                request.Number,
                request.TenantId,
                request.BillingAccountId,
                request.StakeholderId,
                request.Customer,
                StrictEnumParser.ParseOptional<ReceiptSource>(request.Source),
                request.CurrencyCode,
                request.IssuedFromUtc,
                request.IssuedToUtc,
                request.PaidFromUtc,
                request.PaidToUtc,
                StrictEnumParser.ParseOptional<ReceiptSortField>(request.SortBy) ?? ReceiptSortField.IssuedAt,
                StrictEnumParser.ParseOptional<FinancialDocumentSortDirection>(request.SortDirection)
                    ?? FinancialDocumentSortDirection.Descending,
                request.Cursor,
                request.Limit),
            cancellationToken));
    }

    [HttpGet("{receiptId:guid}")]
    [ProducesResponseType<AdminReceiptDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminReceiptDetailResponse>> Get(
        [FromRoute] Guid receiptId,
        CancellationToken cancellationToken)
    {
        var result = await getHandler.HandleAsync(new GetAdminReceiptCommand(receiptId), cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.ReceiptNotFound, "The receipt was not found.")
            : Ok(result);
    }

    [HttpPost("{receiptId:guid}/export")]
    [EnableRateLimiting(RateLimitingPolicyNames.EmailOperationsPolicy)]
    [ProducesResponseType<FinancialDocumentExportAcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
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
                FinancialDocumentExportAccessContext.Administrative),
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
