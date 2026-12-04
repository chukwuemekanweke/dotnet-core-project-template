using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Notifications;

public sealed class When_DerivingNotificationMessageId_Should
{
    [Fact]
    public void ReturnTheSameIdForTheSameSource()
    {
        var sourceId = Guid.CreateVersion7();

        NotificationMessageId.Derive(sourceId, NotificationType.AccountCreated)
            .ShouldBe(NotificationMessageId.Derive(sourceId, NotificationType.AccountCreated));
    }

    [Fact]
    public void ReturnDifferentIdsForDifferentTypesOrDiscriminators()
    {
        var sourceId = Guid.CreateVersion7();
        var ids = new[]
        {
            NotificationMessageId.Derive(sourceId, NotificationType.AccountCreated),
            NotificationMessageId.Derive(sourceId, NotificationType.SignInSuccessful),
            NotificationMessageId.Derive(sourceId, NotificationType.SignInSuccessful, "2"),
            NotificationMessageId.Derive(Guid.CreateVersion7(), NotificationType.AccountCreated)
        };

        ids.Distinct().Count().ShouldBe(ids.Length);
        ids.ShouldNotContain(sourceId);
    }

    [Theory]
    [InlineData("0193a1b2-c3d4-7e5f-8a6b-7c8d9e0f1a2b")]
    [InlineData("3f2504e0-4f89-41d3-9a0c-0305e82c3301")]
    public void ProduceAUuidV7AcceptedByTheMessageTransport(string sourceValue)
    {
        var id = NotificationMessageId.Derive(Guid.Parse(sourceValue), NotificationType.AccountCreated);

        id.Version.ShouldBe(7);
        "89ab".ShouldContain(id.ToString()[19]);
    }

    [Fact]
    public void KeepTheTimestampOfAVersion7Source()
    {
        var sourceId = Guid.CreateVersion7();

        var id = NotificationMessageId.Derive(sourceId, NotificationType.AccountCreated);

        id.ToString()[..13].ShouldBe(sourceId.ToString()[..13]);
    }
}
