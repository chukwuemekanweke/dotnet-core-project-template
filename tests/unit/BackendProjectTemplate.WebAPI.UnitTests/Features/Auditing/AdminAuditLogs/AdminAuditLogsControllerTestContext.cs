using BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;
using BackendProjectTemplate.Application.Exports;
using BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Auditing.AdminAuditLogs;

internal sealed class AdminAuditLogsControllerTestContext
{
    public IAdministrativeAuditReadModelRepository Repository { get; } = Substitute.For<IAdministrativeAuditReadModelRepository>();
    public RequestAdministrativeAuditExportHandler ExportHandler { get; } = CreateExportHandler();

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

    private static RequestAdministrativeAuditExportHandler CreateExportHandler()
    {
        var stakeholders = Substitute.For<IRepository<Stakeholder>>();
        var users = Substitute.For<IAppUserRepository>();
        var permissions = Substitute.For<IUserPermissionService>();
        var currentActor = Substitute.For<ICurrentActor>();
        var exports = Substitute.For<IRepository<ExportRequest>>();
        var requesterValidator = new ExportRequesterValidator(stakeholders, users, permissions);
        var requestCreator = new ExportRequestCreator(
            currentActor,
            stakeholders,
            users,
            exports,
            requesterValidator,
            Substitute.For<ICommandSender>(),
            Substitute.For<IUnitOfWork>(),
            Options.Create(new ExportOptions
            {
                RetentionDays = 7,
                RequestExpirationMinutes = 60,
                PresignedDownloadExpiryMinutes = 5,
                GenerationBatchSize = 1_000,
                ProcessingTimeoutMinutes = 10,
                ProcessingLeaseMinutes = 30,
                CleanupIntervalMinutes = 60,
                MaximumTemporaryFileSizeBytes = 104_857_600
            }),
            TimeProvider.System);
        return new RequestAdministrativeAuditExportHandler(
            requestCreator,
            exports,
            requesterValidator);
    }
}
