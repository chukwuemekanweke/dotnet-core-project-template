using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Exports;

public sealed class When_ValidatingExportRequester_Should
{
    [Fact]
    public async Task RejectAStakeholderReassignedToAnotherIdentity()
    {
        var originalUser = VerifiedUser();
        var reassignedStakeholder = Stakeholder.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
        var export = CreateExport(originalUser.Id, reassignedStakeholder.Id, originalUser.Email!);
        var stakeholders = Substitute.For<IRepository<Stakeholder>>();
        stakeholders.GetByIdAsync(reassignedStakeholder.Id, Arg.Any<CancellationToken>())
            .Returns(reassignedStakeholder);
        var users = Substitute.For<IAppUserRepository>();
        var permissions = Substitute.For<IUserPermissionService>();
        var validator = new ExportRequesterValidator(stakeholders, users, permissions);

        var result = await validator.ValidateAsync(export, reassignedStakeholder.Id, CancellationToken.None);

        result.Status.ShouldBe(ExportRequesterValidationStatus.IdentityChanged);
        await permissions.DidNotReceive().HasPermissionAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequireTheExportTypesCurrentPermission()
    {
        var user = VerifiedUser();
        var stakeholder = Stakeholder.Create(
            user.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
        var export = CreateExport(user.Id, stakeholder.Id, user.Email!);
        var stakeholders = Substitute.For<IRepository<Stakeholder>>();
        stakeholders.GetByIdAsync(stakeholder.Id, Arg.Any<CancellationToken>()).Returns(stakeholder);
        var users = Substitute.For<IAppUserRepository>();
        users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var permissions = Substitute.For<IUserPermissionService>();
        permissions.HasPermissionAsync(user.Id, ApplicationPermissions.Audit.Export, Arg.Any<CancellationToken>())
            .Returns(false);
        var validator = new ExportRequesterValidator(stakeholders, users, permissions);

        var result = await validator.ValidateAsync(export, stakeholder.Id, CancellationToken.None);

        result.Status.ShouldBe(ExportRequesterValidationStatus.AuthorizationRevoked);
    }

    private static AppUser VerifiedUser()
    {
        var user = AppUser.Create("admin@example.com");
        user.Id = Guid.CreateVersion7();
        user.MarkEmailVerified();
        return user;
    }

    private static ExportRequest CreateExport(Guid userId, Guid stakeholderId, string email)
    {
        var requestedAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        return ExportRequest.Create(
            ExportType.AdministrativeAudit,
            userId,
            stakeholderId,
            null,
            Guid.CreateVersion7(),
            email,
            "{}",
            requestedAtUtc,
            requestedAtUtc.AddHours(1));
    }
}
