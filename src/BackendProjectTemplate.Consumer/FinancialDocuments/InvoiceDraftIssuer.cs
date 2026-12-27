using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments.Entities;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Creates and issues the invoice of one obligation for the purchase-payment and renewal workflows. The draft is
/// committed first (issuance must be an UPDATE the integrity triggers re-check), so a crash before issuance leaves a
/// recoverable draft and a replay issues it; a non-draft invoice is never issued again. Outcomes are always decided
/// from committed state.
/// </summary>
public sealed class InvoiceDraftIssuer(
    IRepository<Invoice> invoiceRepository,
    IRepository<Currency> currencyRepository,
    IssueInvoiceHandler issueInvoiceHandler,
    IUnitOfWork unitOfWork)
{
    public async Task<FinancialDocumentCurrency> LoadCurrencyAsync(Guid currencyId, CancellationToken cancellationToken)
    {
        var currency = await currencyRepository.GetByIdAsync(currencyId, cancellationToken)
            ?? throw new FinancialDocumentIssuanceException($"Currency '{currencyId}' was not found.");
        return FinancialDocumentCurrency.FromReferenceData(currency);
    }

    /// <summary>
    /// Persists a draft for the obligation. When another worker documented the obligation first, the source unique
    /// index rejects this draft and the winner's committed invoice is returned instead.
    /// </summary>
    public async Task<Invoice> CreateDraftAsync(
        InvoiceSourceAttribution attribution,
        FinancialDocumentCurrency currency,
        FinancialDocumentIssuanceContextResolver.ResolvedContext context,
        string description,
        ISpecification<Invoice> committedInvoice,
        CancellationToken cancellationToken)
    {
        var draft = Invoice.CreateDraft(attribution, currency);
        draft.SetParties(context.Issuer, context.Recipient);
        draft.AddLine(description, 1, attribution.AgreedAmount!.Value, 0, context.Tax);
        await invoiceRepository.AddAsync(draft, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return draft;
        }
        catch (InvoiceSourceConflictException)
        {
            unitOfWork.DiscardChanges();
            return await invoiceRepository.FirstOrDefaultAsync(committedInvoice, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Invoice draft '{draft.Id}' for tenant '{attribution.TenantId}' lost a source conflict, but no committed invoice was found for the obligation.");
        }
    }

    /// <summary>
    /// Issues a draft (and settles it in the same transaction when <paramref name="settlementPaymentId"/> is given)
    /// and returns the committed invoice. An invoice that is no longer a draft is returned unchanged for the caller to
    /// verify; a draft that could not be issued is a failure, never a silent success.
    /// </summary>
    public async Task<Invoice> IssueAsync(
        Invoice invoice,
        DateTimeOffset dueAtUtc,
        Guid? settlementPaymentId,
        CancellationToken cancellationToken)
    {
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return invoice;
        }

        var invoiceId = invoice.Id;
        var tenantId = invoice.TenantId;
        IssueInvoiceResult? result;
        try
        {
            result = await issueInvoiceHandler.HandleAsync(
                new IssueInvoiceCommand(tenantId, invoiceId, dueAtUtc, SettlementPaymentTransactionId: settlementPaymentId),
                cancellationToken);
        }
        catch (Exception exception) when (exception is FinancialDocumentConcurrencyException or AggregateStateException)
        {
            // Another worker changed the invoice (a concurrency conflict, or it was no longer a draft when reloaded).
            // Continue only if it is no longer a draft; the caller then checks what it became (issued, paid by this
            // payment, or something that needs attention). Otherwise the original failure stands.
            unitOfWork.DiscardChanges();
            if (await ReloadAsync(tenantId, invoiceId, cancellationToken) is { Status: not InvoiceStatus.Draft } winner)
            {
                return winner;
            }

            throw;
        }

        unitOfWork.DiscardChanges();
        var committed = await ReloadAsync(tenantId, invoiceId, cancellationToken)
            ?? throw new CannotProcessMessageNonTransientException(
                $"Invoice '{invoiceId}' for tenant '{tenantId}' was not found after issuance.");
        if (committed.Status == InvoiceStatus.Draft)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Invoice '{invoiceId}' for tenant '{tenantId}' could not be issued{(result is null ? " because its source or settlement evidence was rejected" : string.Empty)}; it remains a draft for recovery.");
        }

        return committed;
    }

    private Task<Invoice?> ReloadAsync(Guid tenantId, Guid invoiceId, CancellationToken cancellationToken) =>
        invoiceRepository.FirstOrDefaultAsync(new InvoiceByTenantAndIdSpecification(tenantId, invoiceId), cancellationToken);
}
