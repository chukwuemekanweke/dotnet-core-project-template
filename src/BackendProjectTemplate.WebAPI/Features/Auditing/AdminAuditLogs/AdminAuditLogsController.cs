using Asp.Versioning;
using BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;
using BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;

/// <summary>
/// Read-only access to the platform-wide administrative audit journal. Reading requires <c>audit.read</c> and
/// exporting requires the separate <c>audit.export</c> permission; both are initially granted to Administrator
/// only. The journal has no create, update or delete endpoints.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route(EndpointUrl.AdminAuditLogs.Route)]
[ExcludeFromUserActivity]
public sealed class AdminAuditLogsController(
    ListAdministrativeAuditLogsValidator listValidator,
    ExportAdministrativeAuditLogsValidator exportValidator,
    ListAdministrativeAuditsHandler listHandler,
    IRequestAdministrativeAuditExportHandler exportHandler) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionPolicyNames.AuditRead)]
    [ProducesResponseType<AdministrativeAuditListPage>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdministrativeAuditListPage>> List(
        [FromQuery] ListAdministrativeAuditLogsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listHandler.HandleAsync(
            new ListAdministrativeAuditsQuery(AdministrativeAuditFilterMapper.ToFilter(request), request.Page, request.PageSize),
            cancellationToken));
    }

    [HttpPost("export")]
    [Authorize(Policy = PermissionPolicyNames.AuditExport)]
    [ProducesResponseType<AdministrativeAuditExportAcceptedResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdministrativeAuditExportAcceptedResponse>> Export(
        [FromBody] ExportAdministrativeAuditLogsRequest request,
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (idempotencyKey == Guid.Empty)
        {
            return ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]> { ["Idempotency-Key"] = ["A non-empty Idempotency-Key header is required."] });
        }

        var validation = await exportValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        var result = await exportHandler.HandleAsync(
            new RequestAdministrativeAuditExportCommand(idempotencyKey, AdministrativeAuditFilterMapper.ToFilter(request)),
            cancellationToken);
        if (result.RequestStatus == RequestAdministrativeAuditExportStatus.VerifiedEmailRequired)
        {
            return ApiProblem.UnprocessableEntity(
                HttpContext,
                AuditErrorCodes.VerifiedEmailRequired,
                "A verified email address is required to receive an export.");
        }

        if (result.RequestStatus != RequestAdministrativeAuditExportStatus.Accepted)
        {
            if (result.RequestStatus == RequestAdministrativeAuditExportStatus.IdempotencyKeyReused)
            {
                return ApiProblem.Conflict(
                    HttpContext,
                    AuditErrorCodes.IdempotencyKeyReused,
                    "The idempotency key was already used for a different export request.");
            }

            return ApiProblem.Forbidden(HttpContext, AuditErrorCodes.AuditExportForbidden, "The requester is no longer available.");
        }

        return AcceptedAtRoute(
            "GetExport",
            new { version = "1.0", exportId = result.ExportId!.Value },
            new AdministrativeAuditExportAcceptedResponse(result.ExportId.Value, result.Status!.Value));
    }
}
