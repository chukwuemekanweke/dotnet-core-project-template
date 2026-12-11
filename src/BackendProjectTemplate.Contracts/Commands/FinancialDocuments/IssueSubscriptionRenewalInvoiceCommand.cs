namespace BackendProjectTemplate.Contracts.Commands.FinancialDocuments;

public sealed record IssueSubscriptionRenewalInvoiceCommand(Guid SubscriptionRenewalId) : BaseCommand;
