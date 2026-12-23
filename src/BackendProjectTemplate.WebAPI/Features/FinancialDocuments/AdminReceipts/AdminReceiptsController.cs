using Asp.Versioning;
using BackendProjectTemplate.Application.FinancialDocuments.Features.DownloadFinancialDocument;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
    DownloadFinancialDocumentHandler downloadHandler) : ControllerBase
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

    [HttpGet("{receiptId:guid}/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPdf([FromRoute] Guid receiptId, CancellationToken cancellationToken)
    {
        var file = await downloadHandler.DownloadReceiptAsync(
            FinancialDocumentAccessScope.Administrative,
            receiptId,
            cancellationToken);
        return file is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.ReceiptNotFound, "The receipt was not found.")
            : File(file.Content, "application/pdf", file.FileName);
    }
}
