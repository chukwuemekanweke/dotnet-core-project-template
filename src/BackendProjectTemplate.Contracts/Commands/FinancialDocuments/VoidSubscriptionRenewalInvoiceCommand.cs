namespace BackendProjectTemplate.Contracts.Commands.FinancialDocuments;

public sealed record VoidSubscriptionRenewalInvoiceCommand(Guid SubscriptionRenewalId, string Reason) : BaseCommand;
