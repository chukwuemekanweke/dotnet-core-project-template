using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Stakeholders.Profiles;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Stakeholders.Profiles;

public sealed class When_GettingProfile_ForMissingStakeholder_Should
{
    [Fact]
    public async Task ReturnNotFound()
    {
        var stakeholderReadModelRepository = Substitute.For<IStakeholderReadModelRepository>();
        var currentActor = Substitute.For<ICurrentActor>();
        var stakeholderId = Guid.CreateVersion7();
        currentActor.ActorId.Returns(stakeholderId.ToString());
        currentActor.TenantId.Returns(Guid.CreateVersion7());
        stakeholderReadModelRepository
            .GetByStakeholderIdAsync(stakeholderId, Arg.Any<CancellationToken>())
            .Returns((StakeholderReadModel?)null);
        var sut = CreateController(stakeholderReadModelRepository, currentActor);

        var result = await sut.GetProfile(CancellationToken.None);

        result.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "stakeholder_not_found");
    }

    private static ProfilesController CreateController(
        IStakeholderReadModelRepository stakeholderReadModelRepository,
        ICurrentActor currentActor)
    {
        var stakeholderRepository = Substitute.For<IRepository<Stakeholder>>();
        var customTelemetryContext = Substitute.For<ICustomTelemetryContext>();
        var unitOfWork = Substitute.For<IUnitOfWork>();

        return ProfilesControllerTestFactory.Create(
            stakeholderReadModelRepository,
            stakeholderRepository,
            customTelemetryContext,
            unitOfWork,
            currentActor);
    }
}
