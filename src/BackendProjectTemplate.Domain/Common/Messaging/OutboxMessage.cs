using BackendProjectTemplate.Contracts;
using BackendProjectTemplate.Domain.Common.Entities;

namespace BackendProjectTemplate.Domain.Common.Messaging;

public sealed class OutboxMessage : Entity, IAggregateRoot
{
    private OutboxMessage()
    {
    }

    private OutboxMessage(
        Guid messageId,
        OutboxMessageKind kind,
        string type,
        string payload,
        string? correlationId,
        string? activityId,
        DateTimeOffset enqueuedAtUtc,
        DateTimeOffset availableAtUtc)
    {
        MessageId = MessageIdValidator.EnsureVersion7(messageId);
        Kind = kind;
        Type = type;
        Payload = payload;
        CorrelationId = correlationId;
        ActivityId = activityId;
        EnqueuedAtUtc = enqueuedAtUtc;
        AvailableAtUtc = availableAtUtc;
    }

    public Guid MessageId { get; private set; }
    public OutboxMessageKind Kind { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public string? CorrelationId { get; private set; }
    public string? ActivityId { get; private set; }
    public DateTimeOffset EnqueuedAtUtc { get; private set; }
    public DateTimeOffset AvailableAtUtc { get; private set; }
    public DateTimeOffset? SentAtUtc { get; private set; }
    public DateTimeOffset? LastAttemptAtUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }

    public static OutboxMessage CreateEvent(
        Guid messageId,
        string type,
        string payload,
        DateTimeOffset occurredAtUtc,
        DateTimeOffset availableAtUtc,
        string? correlationId = null,
        string? activityId = null) =>
        new(messageId, OutboxMessageKind.Event, type, payload, correlationId, activityId, occurredAtUtc, availableAtUtc);

    public static OutboxMessage CreateCommand(
        Guid messageId,
        string type,
        string payload,
        DateTimeOffset requestedAtUtc,
        DateTimeOffset availableAtUtc,
        string? correlationId = null,
        string? activityId = null) =>
        new(messageId, OutboxMessageKind.Command, type, payload, correlationId, activityId, requestedAtUtc, availableAtUtc);

    public void MarkAttempt(DateTimeOffset utcNow, string? error = null)
    {
        AttemptCount++;
        LastAttemptAtUtc = utcNow;
        LastError = error;
    }

    public void MarkFailed(DateTimeOffset utcNow, DateTimeOffset nextAvailableAtUtc, string? error = null)
    {
        MarkAttempt(utcNow, error);
        AvailableAtUtc = nextAvailableAtUtc;
    }

    public void MarkSent(DateTimeOffset utcNow)
    {
        Payload = OutboxPayloadRedactor.RedactAfterDispatch(Type, Payload);
        SentAtUtc = utcNow;
        LastAttemptAtUtc = utcNow;
        LastError = null;
    }
}
