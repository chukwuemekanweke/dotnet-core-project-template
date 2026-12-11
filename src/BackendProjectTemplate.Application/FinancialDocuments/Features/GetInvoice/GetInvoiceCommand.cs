using BackendProjectTemplate.Domain.Common.Auditing;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;

public sealed record GetInvoiceCommand(Guid InvoiceId, ActorContext ActorContext);
