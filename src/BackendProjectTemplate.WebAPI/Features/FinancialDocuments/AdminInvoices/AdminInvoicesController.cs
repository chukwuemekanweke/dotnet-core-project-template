using Asp.Versioning;
using BackendProjectTemplate.Application.FinancialDocuments.Features.DownloadFinancialDocument;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;

/// <summary>
/// Cross-tenant, read-only invoice administration. Requires an active session and <c>financial-documents.read</c>;
/// administrators are platform operators, so <c>tenantId</c> narrows results but never grants access.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = PermissionPolicyNames.FinancialDocumentsRead)]
[Route(EndpointUrl.AdminInvoices.Route)]
public sealed class AdminInvoicesController(
    ListAdminInvoicesValidator listValidator,
    ListAdminInvoicesHandler listHandler,
    GetAdminInvoiceHandler getHandler,
    GetAdminInvoiceStatisticsHandler statisticsHandler,
    DownloadFinancialDocumentHandler downloadHandler) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ListAdminInvoicesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ListAdminInvoicesResponse>> List(
        [FromQuery] ListAdminInvoicesRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listHandler.HandleAsync(
            new ListAdminInvoicesCommand(
                StrictEnumParser.ParseOptional<InvoiceDisplayStatus>(request.Status),
                request.Overdue,
                request.Number,
                request.TenantId,
                request.BillingAccountId,
                request.StakeholderId,
                request.Customer,
                StrictEnumParser.ParseOptional<FinancialDocumentSourceType>(request.SourceType),
                request.CurrencyCode,
                request.IssuedFromUtc,
                request.IssuedToUtc,
                request.DueFromUtc,
                request.DueToUtc,
                request.PaidFromUtc,
                request.PaidToUtc,
                StrictEnumParser.ParseOptional<InvoiceSortField>(request.SortBy) ?? InvoiceSortField.IssuedAt,
                StrictEnumParser.ParseOptional<FinancialDocumentSortDirection>(request.SortDirection)
                    ?? FinancialDocumentSortDirection.Descending,
                request.Cursor,
                request.Limit),
            cancellationToken));
    }

    [HttpGet("summary")]
    [ProducesResponseType<IReadOnlyList<AdminInvoiceStatisticsResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminInvoiceStatisticsResponse>>> Summary(
        [FromQuery] GetAdminInvoiceStatisticsRequest request,
        CancellationToken cancellationToken)
    {
        if (request.IssuedFromUtc.HasValue && request.IssuedToUtc.HasValue &&
            request.IssuedFromUtc.Value >= request.IssuedToUtc.Value)
        {
            return ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]> { [nameof(request.IssuedToUtc)] = ["IssuedToUtc must be after IssuedFromUtc."] });
        }

        return Ok(await statisticsHandler.HandleAsync(
            new GetAdminInvoiceStatisticsCommand(
                request.TenantId,
                request.CurrencyCode,
                request.IssuedFromUtc,
                request.IssuedToUtc),
            cancellationToken));
    }

    [HttpGet("{invoiceId:guid}")]
    [ProducesResponseType<AdminInvoiceDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminInvoiceDetailResponse>> Get(
        [FromRoute] Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var result = await getHandler.HandleAsync(new GetAdminInvoiceCommand(invoiceId), cancellationToken);
        return result is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.InvoiceNotFound, "The invoice was not found.")
            : Ok(result);
    }

    [HttpGet("{invoiceId:guid}/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPdf([FromRoute] Guid invoiceId, CancellationToken cancellationToken)
    {
        var file = await downloadHandler.DownloadInvoiceAsync(
            FinancialDocumentAccessScope.Administrative,
            invoiceId,
            cancellationToken);
        return file is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.InvoiceNotFound, "The invoice was not found.")
            : File(file.Content, "application/pdf", file.FileName);
    }
}
