using BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;
using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Auditing.ListAdministrativeAudits;

public sealed class When_ListingAdministrativeAudits_Should
{
    private static readonly AdministrativeAuditFilter Filter =
        new("hopper", "users.locked", Guid.CreateVersion7(), "User", null, Guid.CreateVersion7(), null, null, null);

    [Fact]
    public async Task StartAtTheNewestRecordAndPointTheNextCursorAtTheLastReturnedOne()
    {
        var repository = Substitute.For<IAdministrativeAuditReadModelRepository>();
        var last = Item(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero));
        repository.ListAsync(new AdministrativeAuditListRequest(Filter, null, null, 10), Arg.Any<CancellationToken>())
            .Returns(new AdministrativeAuditListPage([last], HasMore: true));

        var result = await new ListAdministrativeAuditsHandler(repository)
            .HandleAsync(new ListAdministrativeAuditsQuery(Filter, null, 10), CancellationToken.None);

        result.Items.ShouldHaveSingleItem().ShouldBeSameAs(last);
        CursorPagination.Decode(result.NextCursor).ShouldBe((last.OccurredAtUtc, last.Id));
    }

    [Fact]
    public async Task ContinueAfterTheCursorPositionAndEndWithoutANextCursor()
    {
        var repository = Substitute.For<IAdministrativeAuditReadModelRepository>();
        var position = Item(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero));
        repository.ListAsync(
                new AdministrativeAuditListRequest(Filter, position.OccurredAtUtc, position.Id, 10),
                Arg.Any<CancellationToken>())
            .Returns(new AdministrativeAuditListPage([], HasMore: false));

        var result = await new ListAdministrativeAuditsHandler(repository).HandleAsync(
            new ListAdministrativeAuditsQuery(Filter, CursorPagination.Encode(position.OccurredAtUtc, position.Id), 10),
            CancellationToken.None);

        result.Items.ShouldBeEmpty();
        result.NextCursor.ShouldBeNull();
    }

    private static AdministrativeAuditListItem Item(DateTimeOffset occurredAtUtc) => new(
        Guid.CreateVersion7(),
        occurredAtUtc,
        new AdministrativeAuditActorSummary(Guid.CreateVersion7(), null, "Admin"),
        "users.locked",
        new AdministrativeAuditTargetSummary("User", Guid.CreateVersion7(), "Hopper"),
        null,
        null,
        null,
        "correlation",
        null,
        null);
}
