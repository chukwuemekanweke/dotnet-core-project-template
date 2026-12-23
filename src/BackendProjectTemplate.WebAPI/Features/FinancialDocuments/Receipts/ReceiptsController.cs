using Asp.Versioning;
using BackendProjectTemplate.Application.FinancialDocuments.Features.DownloadFinancialDocument;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;
using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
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
    DownloadFinancialDocumentHandler downloadHandler,
    IFinancialDocumentResendService resendService,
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

    [HttpGet("{receiptId:guid}/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPdf([FromRoute] Guid receiptId, CancellationToken cancellationToken)
    {
        var actor = ActorContext.FromCurrentActor(currentActor);
        var tenantId = actor.TenantId ?? throw new InvalidOperationException("Authenticated tenant id is required.");
        var stakeholderId = actor.StakeholderId ?? throw new InvalidOperationException("Authenticated stakeholder id is required.");
        var file = await downloadHandler.DownloadReceiptAsync(
            FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId),
            receiptId,
            cancellationToken);
        return file is null
            ? ApiProblem.NotFound(HttpContext, FinancialDocumentErrorCodes.ReceiptNotFound, "The receipt was not found.")
            : File(file.Content, "application/pdf", file.FileName);
    }

    [HttpPost("{receiptId:guid}/resend")]
    [EnableRateLimiting(RateLimitingPolicyNames.EmailOperationsPolicy)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Resend(
        [FromRoute] Guid receiptId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKeyHeader,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(idempotencyKeyHeader, out var idempotencyKey) || idempotencyKey == Guid.Empty)
        {
            return ApiProblem.BadRequest(
                HttpContext,
                FinancialDocumentErrorCodes.ResendIdempotencyKeyInvalid,
                "A non-empty UUID Idempotency-Key header is required.");
        }

        var actor = ActorContext.FromCurrentActor(currentActor);
        var scope = FinancialDocumentAccessScope.ForCustomer(
            actor.TenantId ?? throw new InvalidOperationException("Authenticated tenant id is required."),
            actor.StakeholderId ?? throw new InvalidOperationException("Authenticated stakeholder id is required."));
        var result = await resendService.ResendReceiptAsync(scope, receiptId, idempotencyKey, cancellationToken);
        return result switch
        {
            FinancialDocumentResendResult.NotFound => ApiProblem.NotFound(
                HttpContext,
                FinancialDocumentErrorCodes.ReceiptNotFound,
                "The receipt was not found."),
            FinancialDocumentResendResult.RecipientUnavailable => ApiProblem.UnprocessableEntity(
                HttpContext,
                FinancialDocumentErrorCodes.ResendRecipientUnavailable,
                "The receipt has no deliverable snapshotted recipient email."),
            _ => Accepted()
        };
    }
}
