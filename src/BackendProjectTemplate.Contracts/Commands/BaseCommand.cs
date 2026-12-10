using Chidelu.Integration.Messaging.RabbitMQ.Core;

namespace BackendProjectTemplate.Contracts.Commands;

public abstract record BaseCommand : ICommand
{
    private Guid _messageId = Guid.CreateVersion7();

    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid MessageId
    {
        get => _messageId;
        set => _messageId = MessageIdValidator.EnsureVersion7(value);
    }
    public string? FlowId { get; set; }
    public Guid? StakeholderId { get; set; }
    public Guid TenantId { get; set; }
}
