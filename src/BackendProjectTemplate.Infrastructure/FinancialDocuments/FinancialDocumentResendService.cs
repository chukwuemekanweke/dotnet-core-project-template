using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Globalization;

namespace BackendProjectTemplate.Infrastructure.FinancialDocuments;

public sealed class FinancialDocumentResendService(
    IFinancialDocumentReadModelRepository readModelRepository,
    AppDbContext dbContext,
    ICommandSender commandSender,
    TimeProvider timeProvider) : IFinancialDocumentResendService
{
    public async Task<FinancialDocumentResendResult> ResendInvoiceAsync(
        FinancialDocumentAccessScope scope,
        Guid invoiceId,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        var invoice = await readModelRepository.GetInvoiceAsync(scope, invoiceId, cancellationToken);
        if (invoice is null)
        {
            return FinancialDocumentResendResult.NotFound;
        }

        var summary = invoice.Summary;
        return await EnqueueAsync(
            summary.Id,
            "invoice",
            summary.TenantId,
            invoice.Recipient,
            summary.Number ?? summary.Id.ToString("D", CultureInfo.InvariantCulture),
            summary.IssuedAtUtc,
            summary.CurrencyCode,
            summary.GrandTotal,
            idempotencyKey,
            cancellationToken);
    }

    public async Task<FinancialDocumentResendResult> ResendReceiptAsync(
        FinancialDocumentAccessScope scope,
        Guid receiptId,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        var receipt = await readModelRepository.GetReceiptAsync(scope, receiptId, cancellationToken);
        if (receipt is null)
        {
            return FinancialDocumentResendResult.NotFound;
        }

        var summary = receipt.Summary;
        return await EnqueueAsync(
            summary.Id,
            "receipt",
            summary.TenantId,
            receipt.Recipient,
            summary.Number,
            summary.IssuedAtUtc,
            summary.CurrencyCode,
            summary.AmountReceived,
            idempotencyKey,
            cancellationToken);
    }

    private async Task<FinancialDocumentResendResult> EnqueueAsync(
        Guid documentId,
        string documentType,
        Guid tenantId,
        DocumentPartyReadModel? recipient,
        string number,
        DateTimeOffset? issuedAtUtc,
        string currencyCode,
        decimal amount,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("An idempotency key is required.", nameof(idempotencyKey));
        }

        if (recipient?.Email is not { Length: > 0 } email)
        {
            return FinancialDocumentResendResult.RecipientUnavailable;
        }

        var countryId = await dbContext.Set<Country>()
            .Where(country => country.ShortCode == recipient.CountryCode)
            .Select(country => (Guid?)country.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (countryId is null)
        {
            return FinancialDocumentResendResult.RecipientUnavailable;
        }

        var messageId = NotificationMessageId.Derive(
            documentId,
            NotificationType.SubscriptionInvoice,
            $"resend:{documentType}:{idempotencyKey:N}");
        var now = timeProvider.GetUtcNow();
        var command = new SendNotificationCommand(
            tenantId,
            countryId.Value,
            NotificationType.SubscriptionInvoice,
            NotificationMedium.Email,
            new EmailNotificationContent(email, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DocumentType"] = documentType,
                ["DocumentId"] = documentId.ToString("D", CultureInfo.InvariantCulture),
                ["InvoiceNumber"] = number,
                ["InvoiceDate"] = (issuedAtUtc ?? now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["Currency"] = currencyCode,
                ["AmountDue"] = amount.ToString(CultureInfo.InvariantCulture)
            }))
        {
            MessageId = messageId,
            TenantId = tenantId,
            RequestedAt = now
        };
        await commandSender.SendAsync(command, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return FinancialDocumentResendResult.Queued;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: OutboxMessageConfiguration.MessageIdUniqueIndexName
        } && exception.Entries.Any(entry => entry.Entity is OutboxMessage message && message.MessageId == messageId))
        {
            // The deterministic message id is the database arbitration point. Clear the failed Added entry so this
            // scoped context remains usable and report the committed winner as the same accepted operation.
            var entry = exception.Entries.Single(candidate =>
                candidate.Entity is OutboxMessage message && message.MessageId == messageId);
            entry.State = EntityState.Detached;
            return FinancialDocumentResendResult.AlreadyQueued;
        }
    }
}
