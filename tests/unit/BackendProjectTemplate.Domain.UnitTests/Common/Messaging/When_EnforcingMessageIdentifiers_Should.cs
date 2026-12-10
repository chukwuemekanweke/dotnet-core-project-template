using BackendProjectTemplate.Contracts.Commands;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Messaging;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Messaging;

public sealed class When_EnforcingMessageIdentifiers_Should
{
    [Fact]
    public void CreateCommandsAndEventsWithUuidV7Identifiers()
    {
        new TestCommand().MessageId.Version.ShouldBe(7);
        new TestEvent().MessageId.Version.ShouldBe(7);
    }

    [Fact]
    public void RejectANonUuidV7CommandIdentifier()
    {
        var command = new TestCommand();

        var exception = Should.Throw<ArgumentException>(() => command.MessageId = Guid.NewGuid());

        exception.ParamName.ShouldBe("messageId");
    }

    [Fact]
    public void RejectANonUuidV7EventIdentifier()
    {
        var @event = new TestEvent();

        var exception = Should.Throw<ArgumentException>(() => @event.MessageId = Guid.NewGuid());

        exception.ParamName.ShouldBe("messageId");
    }

    [Fact]
    public void RejectANonUuidV7OutboxIdentifier()
    {
        var exception = Should.Throw<ArgumentException>(() => OutboxMessage.CreateCommand(
            Guid.NewGuid(),
            typeof(TestCommand).FullName!,
            "{}",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow));

        exception.ParamName.ShouldBe("messageId");
    }

    [Fact]
    public void RejectANonUuidV7InboxIdentifier()
    {
        var exception = Should.Throw<ArgumentException>(() => MessageInbox.Create(
            Guid.NewGuid(),
            typeof(TestCommand).FullName!,
            DateTimeOffset.UtcNow));

        exception.ParamName.ShouldBe("messageId");
    }

    private sealed record TestCommand : BaseCommand;
    private sealed record TestEvent : BaseEvent;
}
