namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>One keyset page of billing history, newest first. <see cref="HasMore"/> is true when a further page exists.</summary>
public sealed record CustomerBillingHistoryPage(IReadOnlyList<CustomerBillingHistoryItemReadModel> Items, bool HasMore);
