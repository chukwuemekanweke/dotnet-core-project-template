using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Application.Subscriptions.Features.GetBillingHistory;

public sealed record GetBillingHistoryCommand(
    BillingAccountOwnerType BillingAccountOwnerType,
    string? Cursor,
    int Limit,
    ActorContext ActorContext);
