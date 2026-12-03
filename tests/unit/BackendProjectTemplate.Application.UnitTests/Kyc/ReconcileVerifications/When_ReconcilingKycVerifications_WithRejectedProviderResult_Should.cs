using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Kyc;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Kyc.ReconcileVerifications;

public sealed class When_ReconcilingKycVerifications_WithRejectedProviderResult_Should
{
    [Fact]
    public async Task RejectAttemptAndPublishRejectionEvent()
    {
        var context = new KycReconciliationTestContext();
        var (stakeholder, verification) = context.CreateAttempt("verification-1");
        context.ReturnEligible(verification);
        context.Provider.GetVerificationAsync("verification-1", Arg.Any<CancellationToken>())
            .Returns(new KycProviderVerificationResult("verification-1", "applicant-1", KycVerificationTransition.Rejected));

        await context.RunAsync();

        verification.Status.ShouldBe(KycVerificationStatus.Rejected);
        stakeholder.IsVerified.ShouldBeFalse();
        await context.EventPublisher.Received(1).PublishAsync(
            Arg.Is<StakeholderKycRejected>(value =>
                value.KycVerificationId == verification.Id &&
                value.StakeholderId == stakeholder.Id &&
                value.TenantId == verification.TenantId),
            Arg.Any<CancellationToken>());
        await context.EventPublisher.DidNotReceive().PublishAsync(
            Arg.Any<StakeholderKycVerified>(), Arg.Any<CancellationToken>());
    }
}
