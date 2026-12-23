using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace BackendProjectTemplate.Infrastructure.FinancialDocuments;

public sealed class FinancialDocumentResendService(
    IFinancialDocumentReadModelRepository readModelRepository,
    AppDbContext dbContext,
    ICurrentActor currentActor,
    TimeProvider timeProvider) : IFinancialDocumentResendService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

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
        if (await dbContext.Set<OutboxMessage>().AnyAsync(message => message.MessageId == messageId, cancellationToken))
        {
            return FinancialDocumentResendResult.AlreadyQueued;
        }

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
        var type = command.GetType();
        var outbox = OutboxMessage.CreateCommand(
            messageId,
            type.FullName ?? type.Name,
            JsonSerializer.Serialize(command, type, SerializerOptions),
            now,
            now,
            currentActor.CorrelationId,
            Activity.Current?.Id);
        await dbContext.Set<OutboxMessage>().AddAsync(outbox, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return FinancialDocumentResendResult.Queued;
    }
}
