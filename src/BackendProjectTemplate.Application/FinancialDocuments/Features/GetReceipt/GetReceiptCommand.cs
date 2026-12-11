using BackendProjectTemplate.Domain.Common.Auditing;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;

public sealed record GetReceiptCommand(Guid ReceiptId, ActorContext ActorContext);
