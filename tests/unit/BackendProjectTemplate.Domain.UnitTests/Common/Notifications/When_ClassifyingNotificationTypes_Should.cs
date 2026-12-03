using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Notifications;

public sealed class When_ClassifyingNotificationTypes_Should
{
    [Fact]
    public void ClassifyEveryNotificationType()
    {
        foreach (var notificationType in Enum.GetValues<NotificationType>())
        {
            NotificationPolicy.IsClassified(notificationType).ShouldBeTrue(notificationType.ToString());
        }
    }

    [Fact]
    public void MakeOnlyRenewalRemindersOptional()
    {
        Enum.GetValues<NotificationType>()
            .Where(NotificationPolicy.IsOptional)
            .ShouldBe([NotificationType.SubscriptionRenewalReminder, NotificationType.UpcomingRenewal], ignoreOrder: true);
    }

    [Theory]
    [InlineData(NotificationType.ResetPasswordOtp, NotificationCategory.Authentication)]
    [InlineData(NotificationType.SignInSuccessful, NotificationCategory.Security)]
    [InlineData(NotificationType.AdminRoleChanged, NotificationCategory.Security)]
    [InlineData(NotificationType.KycRejected, NotificationCategory.Kyc)]
    [InlineData(NotificationType.AccountCreated, NotificationCategory.Account)]
    [InlineData(NotificationType.PaymentFailed, NotificationCategory.Payments)]
    [InlineData(NotificationType.SubscriptionInvoice, NotificationCategory.Invoices)]
    public void KeepSecurityAccountAndPaymentNoticesMandatory(NotificationType notificationType, NotificationCategory category)
    {
        NotificationPolicy.GetCategory(notificationType).ShouldBe(category);
        NotificationPolicy.IsOptional(notificationType).ShouldBeFalse();
    }

    [Fact]
    public void TreatUnknownValuesAsMandatory()
    {
        NotificationPolicy.IsOptional((NotificationType)999).ShouldBeFalse();
    }
}
