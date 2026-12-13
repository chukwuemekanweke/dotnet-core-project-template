using BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;
using BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Auditing.AdminAuditLogs;

internal sealed class AdminAuditLogsControllerTestContext
{
    public IAdministrativeAuditReadModelRepository Repository { get; } = Substitute.For<IAdministrativeAuditReadModelRepository>();
    public IRequestAdministrativeAuditExportHandler ExportHandler { get; } = Substitute.For<IRequestAdministrativeAuditExportHandler>();

    public AdminAuditLogsController CreateController()
    {
        var controller = new AdminAuditLogsController(
            new ListAdministrativeAuditLogsValidator(),
            new ExportAdministrativeAuditLogsValidator(),
            new ListAdministrativeAuditsHandler(Repository),
            ExportHandler)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }
}
