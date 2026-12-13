using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Analytics.ReadModels;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Analytics.Features;

public sealed class ListRegisteredUsersHandler(
    IRegistrationAnalyticsReadModelRepository repository,
    TimeProvider timeProvider,
    IOptions<AdministrativeAnalyticsOptions> options)
{
    private readonly AdministrativeAnalyticsOptions _options = options.Value;

    public async Task<ListRegisteredUsersResult> HandleAsync(
        RegistrationListQuery query,
        CancellationToken cancellationToken)
    {
        var to = query.To ?? DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var from = query.From ?? to.AddDays(-(_options.DefaultRangeDays - 1));
        var (cursorCreatedAtUtc, cursorStakeholderId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListAsync(
            new RegisteredUserListRequest(
                StartOfDay(from),
                StartOfDay(to.AddDays(1)),
                query.TenantId,
                cursorCreatedAtUtc,
                cursorStakeholderId,
                query.Limit),
            cancellationToken);
        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].SignUpTimestamp, page.Items[^1].StakeholderId)
            : null;
        return new ListRegisteredUsersResult(page.Items, nextCursor);
    }

    private static DateTimeOffset StartOfDay(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

}
