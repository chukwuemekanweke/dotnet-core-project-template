using BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Options;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Exports;

public sealed class When_CreatingExportDownload_Should
{
    [Fact]
    public async Task BoundTheSignedUrlToTheExportExpiration()
    {
        var utcNow = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var user = AppUser.Create("admin@example.com");
        user.Id = Guid.CreateVersion7();
        user.MarkEmailVerified();
        var stakeholder = Stakeholder.Create(
            user.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
        var export = CreateCompletedExport(user.Id, stakeholder.Id, utcNow, utcNow.AddMinutes(2));
        var exports = Substitute.For<IRepository<ExportRequest>>();
        exports.GetByIdAsync(export.Id, Arg.Any<CancellationToken>()).Returns(export);
        var stakeholders = Substitute.For<IRepository<Stakeholder>>();
        stakeholders.GetByIdAsync(stakeholder.Id, Arg.Any<CancellationToken>()).Returns(stakeholder);
        var users = Substitute.For<IAppUserRepository>();
        users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var permissions = Substitute.For<IUserPermissionService>();
        permissions.HasPermissionAsync(user.Id, ApplicationPermissions.Audit.Export, Arg.Any<CancellationToken>())
            .Returns(true);
        var storage = Substitute.For<IObjectStorageService>();
        ObjectStoragePresignedDownloadRequest? captured = null;
        storage.CreatePrivatePresignedDownloadAsync(
                Arg.Do<ObjectStoragePresignedDownloadRequest>(request => captured = request),
                Arg.Any<CancellationToken>())
            .Returns(new ObjectStoragePresignedDownloadResult("https://download.test", utcNow.AddMinutes(2)));
        var actor = Substitute.For<ICurrentActor>();
        actor.ActorId.Returns(stakeholder.Id.ToString());
        var handler = new CreateExportDownloadHandler(
            actor,
            exports,
            new ExportRequesterValidator(stakeholders, users, permissions),
            storage,
            Options.Create(new ExportOptions { PresignedDownloadExpiryMinutes = 5 }),
            new FixedTimeProvider(utcNow));

        var result = await handler.HandleAsync(export.Id, CancellationToken.None);

        result.Status.ShouldBe(CreateExportDownloadStatus.Created);
        captured.ShouldNotBeNull();
        captured.ExpiresAtUtc.ShouldBe(export.ExpiresAtUtc!.Value);
    }

    [Fact]
    public async Task ReturnExpiredBeforeEvaluatingReadiness()
    {
        var utcNow = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var user = AppUser.Create("admin@example.com");
        user.Id = Guid.CreateVersion7();
        user.MarkEmailVerified();
        var stakeholder = Stakeholder.Create(
            user.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
        var export = ExportRequest.Create(
            ExportType.AdministrativeAudit,
            user.Id,
            stakeholder.Id,
            null,
            Guid.CreateVersion7(),
            "admin@example.com",
            "{}",
            utcNow.AddHours(-2),
            utcNow.AddHours(-1));
        var exports = Substitute.For<IRepository<ExportRequest>>();
        exports.GetByIdAsync(export.Id, Arg.Any<CancellationToken>()).Returns(export);
        var actor = Substitute.For<ICurrentActor>();
        actor.ActorId.Returns(export.RequestedByStakeholderId.ToString());
        var stakeholders = Substitute.For<IRepository<Stakeholder>>();
        stakeholders.GetByIdAsync(stakeholder.Id, Arg.Any<CancellationToken>()).Returns(stakeholder);
        var users = Substitute.For<IAppUserRepository>();
        users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var permissions = Substitute.For<IUserPermissionService>();
        permissions.HasPermissionAsync(user.Id, ApplicationPermissions.Audit.Export, Arg.Any<CancellationToken>())
            .Returns(true);
        var handler = new CreateExportDownloadHandler(
            actor,
            exports,
            new ExportRequesterValidator(
                stakeholders,
                users,
                permissions),
            Substitute.For<IObjectStorageService>(),
            Options.Create(new ExportOptions { PresignedDownloadExpiryMinutes = 5 }),
            new FixedTimeProvider(utcNow));

        var result = await handler.HandleAsync(export.Id, CancellationToken.None);

        result.Status.ShouldBe(CreateExportDownloadStatus.Expired);
    }

    private static ExportRequest CreateCompletedExport(
        Guid userId,
        Guid stakeholderId,
        DateTimeOffset utcNow,
        DateTimeOffset expiresAtUtc)
    {
        var export = ExportRequest.Create(
            ExportType.AdministrativeAudit,
            userId,
            stakeholderId,
            null,
            Guid.CreateVersion7(),
            "admin@example.com",
            "{}",
            utcNow.AddMinutes(-10),
            utcNow.AddHours(1));
        var token = export.Claim(utcNow.AddMinutes(-5), TimeSpan.FromMinutes(30));
        export.Complete(
            token,
            "exports/administrative-audit/file.csv",
            "cloudflare_r2",
            "file.csv",
            "text/csv",
            10,
            1,
            utcNow.AddMinutes(-1),
            expiresAtUtc);
        return export;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
