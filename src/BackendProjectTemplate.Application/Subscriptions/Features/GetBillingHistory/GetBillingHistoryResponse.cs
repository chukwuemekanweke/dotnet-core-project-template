namespace BackendProjectTemplate.Application.Subscriptions.Features.GetBillingHistory;

/// <summary>A page of billing history, newest first, and the cursor for the next page, or null on the last page.</summary>
public sealed record GetBillingHistoryResponse(
    IReadOnlyList<BillingHistoryItemResponse> Items,
    string? NextCursor);
