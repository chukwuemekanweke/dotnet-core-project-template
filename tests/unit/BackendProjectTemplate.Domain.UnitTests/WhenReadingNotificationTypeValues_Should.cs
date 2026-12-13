using BackendProjectTemplate.Contracts.Commands.Notifications;

namespace BackendProjectTemplate.Domain.UnitTests;

public sealed class WhenReadingNotificationTypeValues_Should
{
    // Integers are persisted in the database and the outbox; names travel through RabbitMQ.
    // Both must stay stable, so a rename or renumbering fails this test.
    private static readonly IReadOnlyDictionary<string, int> ExpectedValues = new Dictionary<string, int>
    {
        ["AccountCreated"] = 1,
        ["EmailConfirmationOtp"] = 2,
        ["ResetPasswordOtp"] = 3,
        ["PasswordResetSuccessful"] = 4,
        ["EmailConfirmationFollowUp"] = 5,
        ["SignInSuccessful"] = 6,
        ["AccountLocked"] = 7,
        ["TrialExpired"] = 8,
        ["SubscriptionCancelled"] = 9,
        ["SubscriptionInvoice"] = 10,
        ["SubscriptionRenewalReminder"] = 11,
        ["SecuritySettingChanged"] = 12,
        ["KycVerified"] = 13,
        ["KycRejected"] = 14,
        ["AdminRoleChanged"] = 15,
        ["SubscriptionActivated"] = 16,
        ["SubscriptionAllocated"] = 17,
        ["UpcomingRenewal"] = 18,
        ["PaymentFailed"] = 19,
        ["WalletTopUpSucceeded"] = 20,
        ["ExportReady"] = 21
    };

    [Fact]
    public void PreservePersistedNumericAndSerializedNameCompatibility()
    {
        var actual = Enum.GetValues<NotificationType>().ToDictionary(value => value.ToString(), value => (int)value);

        actual.ShouldBe(ExpectedValues, ignoreOrder: true);
    }
}
