using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Messaging;
using System.Text.Json;

namespace BackendProjectTemplate.Domain.UnitTests;

public sealed class WhenMarkingOutboxNotificationSent_Should
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void RedactOtpFromRetainedPayloadButKeepOtherContent()
    {
        var command = new SendNotificationCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            NotificationType.ResetPasswordOtp,
            NotificationMedium.Email,
            new EmailNotificationContent(
                "ada@test.local",
                new Dictionary<string, string>
                {
                    ["OtpCode"] = "481902",
                    ["FirstName"] = "Ada"
                }));
        var message = CreateOutboxMessage(command);
        message.Payload.ShouldContain("481902");

        message.MarkSent(DateTimeOffset.UtcNow);

        message.Payload.ShouldNotContain("481902");
        message.Payload.ShouldContain("Ada");
        var roundTripped = (SendNotificationCommand)JsonSerializer.Deserialize(
            message.Payload,
            typeof(SendNotificationCommand),
            SerializerOptions)!;
        roundTripped.MessageId.ShouldBe(command.MessageId);
        roundTripped.NotificationContent.Content["OtpCode"].ShouldBe(OutboxPayloadRedactor.RedactedValue);
    }

    [Fact]
    public void LeaveOtherMessageTypesUntouched()
    {
        const string payload = "{\"notificationContent\":{\"content\":{\"OtpCode\":\"481902\"}}}";
        var message = OutboxMessage.CreateCommand(
            Guid.CreateVersion7(),
            "BackendProjectTemplate.Contracts.Commands.Other",
            payload,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        message.MarkSent(DateTimeOffset.UtcNow);

        message.Payload.ShouldBe(payload);
    }

    [Fact]
    public void KeepPayloadWhileDispatchHasOnlyFailed()
    {
        var command = new SendNotificationCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            NotificationType.EmailConfirmationOtp,
            NotificationMedium.Email,
            new EmailNotificationContent("ada@test.local", new Dictionary<string, string> { ["OtpCode"] = "481902" }));
        var message = CreateOutboxMessage(command);

        message.MarkFailed(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(1), "broker unavailable");

        message.Payload.ShouldContain("481902");
    }

    private static OutboxMessage CreateOutboxMessage(SendNotificationCommand command) =>
        OutboxMessage.CreateCommand(
            command.MessageId,
            typeof(SendNotificationCommand).FullName!,
            JsonSerializer.Serialize(command, SerializerOptions),
            command.RequestedAt,
            command.RequestedAt);
}
