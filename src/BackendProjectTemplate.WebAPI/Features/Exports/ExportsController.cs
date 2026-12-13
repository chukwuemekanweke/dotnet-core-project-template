using Asp.Versioning;
using BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;
using BackendProjectTemplate.Application.Exports.Features.GetExport;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Exports;

[ApiController]
[ApiVersion("1.0")]
[Route(EndpointUrl.Exports.Route)]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[ExcludeFromUserActivity]
public sealed class ExportsController(
    GetExportHandler getExportHandler,
    CreateExportDownloadHandler createDownloadHandler) : ControllerBase
{
    [HttpGet("{exportId:guid}", Name = "GetExport")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<ExportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExportResponse>> Get(
        [FromRoute] Guid exportId,
        CancellationToken cancellationToken)
    {
        var export = await getExportHandler.HandleAsync(exportId, cancellationToken);
        return export is null
            ? ApiProblem.NotFound(HttpContext, ExportErrorCodes.NotFound, "The export was not found.")
            : Ok(new ExportResponse(
                export.ExportId, export.ExportType, export.Status, export.FileName, export.ContentType,
                export.FileSizeInBytes, export.RecordCount, export.RequestedAtUtc, export.CompletedAtUtc,
                export.ExpiresAtUtc, export.FailureCode));
    }

    [HttpGet("{exportId:guid}/download")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public async Task<IActionResult> Download(
        [FromRoute] Guid exportId,
        CancellationToken cancellationToken)
    {
        var result = await createDownloadHandler.HandleAsync(exportId, cancellationToken);
        return result.Status switch
        {
            CreateExportDownloadStatus.Created => Redirect(result.DownloadUrl!),
            CreateExportDownloadStatus.NotFound => ApiProblem.NotFound(HttpContext, ExportErrorCodes.NotFound, "The export was not found."),
            CreateExportDownloadStatus.NotReady => ApiProblem.Conflict(HttpContext, ExportErrorCodes.NotReady, "The export is not ready for download."),
            CreateExportDownloadStatus.Expired => ApiProblem.Status(HttpContext, StatusCodes.Status410Gone, ExportErrorCodes.Expired, "The export has expired."),
            CreateExportDownloadStatus.IdentityChanged => ApiProblem.Forbidden(HttpContext, ExportErrorCodes.IdentityChanged, "The verified export recipient has changed."),
            _ => ApiProblem.Forbidden(HttpContext, ExportErrorCodes.Forbidden, "The export is no longer authorized.")
        };
    }
}
