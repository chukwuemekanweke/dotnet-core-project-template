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

    [Fact]
    public void ProduceAnRfc4122Identifier()
    {
        var id = NotificationMessageId.Derive(Guid.CreateVersion7(), NotificationType.AccountCreated).ToString();

        id[14].ShouldBe('8');
        "89ab".ShouldContain(id[19]);
    }
}
