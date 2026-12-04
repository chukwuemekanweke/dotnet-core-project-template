using BackendProjectTemplate.Application.Authentication.Features.CompletePasswordReset;
using BackendProjectTemplate.Application.UnitTests.Authentication;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Observability;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests;

public sealed class WhenCompletingPasswordResetWithInvalidOtp_Should
{
    [Fact]
    public async Task ReturnInvalidOtp()
    {
        var context = new AuthenticationFlowTestContext();
        var user = context.CreateUser();
        var otp = AuthenticationTestData.Otp();

        context.IdentityService.FindByEmailAsync(user.Email!).Returns(user);
        context.TwoFactorOtpService.ValidateOtpAsync(user.Id, otp, OtpIntent.PasswordReset, Arg.Any<CancellationToken>())
            .Returns(false);

        var result = await context.CreateCompletePasswordResetHandler().HandleAsync(
            AuthenticationFlowTestContext.CreateCompletePasswordResetCommand(
                email: user.Email,
                otp: otp),
            CancellationToken.None);

        result.Status.ShouldBe(CompletePasswordResetStatus.InvalidOtp);
        await context.EventPublisher.DidNotReceiveWithAnyArgs().PublishAsync<UserPasswordResetCompleted>(default!, default);
        await context.IdentityService.DidNotReceive().ResetPasswordAsync(
            Arg.Any<Domain.Authentication.Entities.AppUser>(),
            Arg.Any<string>());
        context.CustomTelemetryContext.Received().AddCustomEvent(
            Observability.EventNames.Authentication.PasswordResetCompletionFailed,
            Arg.Is<Dictionary<string, string>>(properties =>
                properties[Observability.PropertyNames.Common.FailureReason] == ObservabilityFailureReasons.InvalidOtp));
    }
}

