using BackendProjectTemplate.Domain.Common.Localization;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Notifications.EmailTemplates;

public sealed class When_ValidatingSupportedLanguages_WithCompleteTemplateSets_Should
{
    private static readonly string[] RequiredTemplates =
    [
        "AccountCreated.html",
        "AccountLocked.html",
        "AdminRoleChanged.html",
        "CancelledSubscription.html",
        "ConfirmEmail.html",
        "EmailConfirmationFollowUp.html",
        "ExportReady.html",
        "Invoice.html",
        "KycRejected.html",
        "KycVerified.html",
        "PasswordResetSuccessful.html",
        "PaymentFailed.html",
        "ResetPassword.html",
        "SecuritySettingChanged.html",
        "SignInSuccessful.html",
        "SubscriptionActivated.html",
        "SubscriptionAllocated.html",
        "SubscriptionRenewalReminder.html",
        "TrialExpired.html",
        "UpcomingRenewal.html",
        "WalletTopUpSucceeded.html"
    ];

    [Fact]
    public void ContainEveryRequiredEmailTemplate()
    {
        var templatesRoot = Path.Combine(AppContext.BaseDirectory, "EmailTemplates", "TemplateSets", "default");

        foreach (var language in SupportedLanguages.All)
        {
            File.Exists(Path.Combine(templatesRoot, language, "BaseTemplate.html")).ShouldBeTrue();
            var notificationDirectory = Path.Combine(templatesRoot, language, "NotificationTypes");
            Directory.GetFiles(notificationDirectory, "*.html")
                .Select(Path.GetFileName)
                .OrderBy(fileName => fileName)
                .ShouldBe(RequiredTemplates.OrderBy(fileName => fileName));
        }
    }
}
