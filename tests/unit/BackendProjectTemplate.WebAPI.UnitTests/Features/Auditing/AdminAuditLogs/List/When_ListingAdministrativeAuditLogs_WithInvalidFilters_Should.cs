using BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Auditing.AdminAuditLogs.List;

public sealed class When_ListingAdministrativeAuditLogs_WithInvalidFilters_Should
{
    [Fact]
    public async Task ReturnValidationProblemsWithoutQueryingTheJournal()
    {
        var context = new AdminAuditLogsControllerTestContext();
        var request = new ListAdministrativeAuditLogsRequest(
            Search: "x",
            Action: "users.lockd",
            ActorUserId: Guid.Empty,
            TargetType: "Invoice",
            TenantId: Guid.Empty,
            CorrelationId: new string('c', 200),
            FromUtc: new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero),
            ToUtc: new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
            Cursor: "not-a-cursor",
            Limit: 101);

        var result = await context.CreateController().List(request, CancellationToken.None);

        var problem = result.Result.ShouldBeValidationProblem();
        problem.Errors.Keys.ShouldBe(
            ["Search", "Action", "ActorUserId", "TargetType", "TenantId", "CorrelationId", "ToUtc", "Cursor", "Limit"],
            ignoreOrder: true);
        await context.Repository.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
    }
}
