using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Kyc;
using BackendProjectTemplate.Domain.Kyc.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Kyc;

public sealed class When_HandlingKycWebhookReceived_WithDuplicateRejection_Should
{
    [Fact]
    public async Task PublishOneRejectionEventForTheAttempt()
    {
        var context = new KycConsumerTestContext();
        var now = context.Clock.GetUtcNow();
        var tenantId = Guid.CreateVersion7();
        var stakeholder = Stakeholder.Create(
            Guid.CreateVersion7(), tenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
        var verification = KycVerification.Start(
            tenantId, stakeholder.Id, KycProviderKeys.Kycaid, "external-1", null, now.AddMinutes(-10));
        var first = CreateWebhook("request-1", verification, now);
        var duplicate = CreateWebhook("request-2", verification, now);
        context.WebhookInboxRepository.GetByIdAsync(first.Id, Arg.Any<CancellationToken>()).Returns(first);
        context.WebhookInboxRepository.GetByIdAsync(duplicate.Id, Arg.Any<CancellationToken>()).Returns(duplicate);
        context.VerificationRepository.FirstOrDefaultAsync(
                Arg.Any<ISpecification<KycVerification>>(), Arg.Any<CancellationToken>())
            .Returns(verification);

        await context.CreateHandler().HandleAsync(
            new KycWebhookReceived { WebhookInboxId = first.Id, RequestId = first.RequestId }, CancellationToken.None);
        await context.CreateHandler().HandleAsync(
            new KycWebhookReceived { WebhookInboxId = duplicate.Id, RequestId = duplicate.RequestId }, CancellationToken.None);

        verification.Status.ShouldBe(KycVerificationStatus.Rejected);
        await context.EventPublisher.Received(1).PublishAsync(
            Arg.Is<StakeholderKycRejected>(value =>
                value.KycVerificationId == verification.Id &&
                value.StakeholderId == stakeholder.Id &&
                value.TenantId == tenantId),
            Arg.Any<CancellationToken>());
        await context.EventPublisher.DidNotReceive().PublishAsync(
            Arg.Any<StakeholderKycVerified>(), Arg.Any<CancellationToken>());
    }

    private static KycWebhookInbox CreateWebhook(string requestId, KycVerification verification, DateTimeOffset now) =>
        KycWebhookInbox.Create(
            KycProviderKeys.Kycaid, requestId, "VERIFICATION_COMPLETED", "verification-1", null,
            "applicant-1", verification.ExternalApplicantId, "completed", false, now);
}
