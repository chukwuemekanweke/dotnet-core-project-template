using BackendProjectTemplate.Application.Common.Pagination;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.Subscriptions;

public sealed record BillingHistoryRequest(
    string BillingAccountOwnerType,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
