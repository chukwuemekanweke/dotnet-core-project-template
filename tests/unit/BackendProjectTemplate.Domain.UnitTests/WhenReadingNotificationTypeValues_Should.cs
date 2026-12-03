using BackendProjectTemplate.Contracts.Commands.Notifications;

namespace BackendProjectTemplate.Domain.UnitTests;

public sealed class WhenReadingNotificationTypeValues_Should
{
    [Fact]
    public void PreservePersistedNumericCompatibility()
    {
        ((int)NotificationType.AccountCreated).ShouldBe(1);
        ((int)NotificationType.EmailConfirmationOtp).ShouldBe(2);
        ((int)NotificationType.ResetPasswordOtp).ShouldBe(3);
        ((int)NotificationType.PasswordResetSuccessful).ShouldBe(4);
        ((int)NotificationType.EmailConfirmationFollowUp).ShouldBe(5);
        ((int)NotificationType.SignInSuccessful).ShouldBe(6);
        ((int)NotificationType.AccountLocked).ShouldBe(7);
        ((int)NotificationType.TrialExpired).ShouldBe(8);
        ((int)NotificationType.SubscriptionCancelled).ShouldBe(9);
        ((int)NotificationType.SubscriptionInvoice).ShouldBe(10);
        ((int)NotificationType.SubscriptionRenewalReminder).ShouldBe(11);
    }
}
