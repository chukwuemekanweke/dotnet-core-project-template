using Chidelu.Integration.Messaging.RabbitMQ.Core;

namespace BackendProjectTemplate.Contracts.Events;

public abstract record BaseEvent : IEvent
{
    private Guid _messageId = Guid.CreateVersion7();

    public DateTimeOffset OccuredAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid MessageId
    {
        get => _messageId;
        set => _messageId = MessageIdValidator.EnsureVersion7(value);
    }
    public string? FlowId { get; set; }
    public Guid? StakeholderId { get; set; }
    public Guid TenantId { get; set; }
}
