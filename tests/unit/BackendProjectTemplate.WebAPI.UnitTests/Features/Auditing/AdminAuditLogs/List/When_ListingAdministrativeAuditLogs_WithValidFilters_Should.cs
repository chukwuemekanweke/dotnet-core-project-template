using BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;
using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Auditing.AdminAuditLogs.List;

public sealed class When_ListingAdministrativeAuditLogs_WithValidFilters_Should
{
    [Fact]
    public async Task PassTrimmedFiltersAndCursorPositionToTheJournal()
    {
        var context = new AdminAuditLogsControllerTestContext();
        var tenantId = Guid.CreateVersion7();
        var occurredAtUtc = new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        var cursorId = Guid.CreateVersion7();
        context.Repository.ListAsync(Arg.Any<AdministrativeAuditListRequest>(), Arg.Any<CancellationToken>())
            .Returns(new AdministrativeAuditListPage([], HasMore: false));

        var result = await context.CreateController().List(
            new ListAdministrativeAuditLogsRequest(
                Search: "  hopper ",
                Action: "users.locked",
                TenantId: tenantId,
                Cursor: CursorPagination.Encode(occurredAtUtc, cursorId),
                Limit: 5),
            CancellationToken.None);

        var body = result.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<ListAdministrativeAuditsResult>();
        body.Items.ShouldBeEmpty();
        body.NextCursor.ShouldBeNull();
        await context.Repository.Received(1).ListAsync(
            Arg.Is<AdministrativeAuditListRequest>(request =>
                request.Filter.Search == "hopper" &&
                request.Filter.Action == "users.locked" &&
                request.Filter.TenantId == tenantId &&
                request.CursorOccurredAtUtc == occurredAtUtc &&
                request.CursorId == cursorId &&
                request.Limit == 5),
            Arg.Any<CancellationToken>());
    }
}
