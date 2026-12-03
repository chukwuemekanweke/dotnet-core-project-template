namespace BackendProjectTemplate.Contracts.Events;

/// <summary>
/// Published once, in the same transaction as the transition of a verification attempt to Rejected.
/// Carries no provider decision details: the provider gives no customer-safe reason.
/// </summary>
public sealed record StakeholderKycRejected : BaseEvent
{
    public Guid KycVerificationId { get; init; }
}
