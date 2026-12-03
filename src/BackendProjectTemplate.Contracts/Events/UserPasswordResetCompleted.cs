namespace BackendProjectTemplate.Contracts.Events;

/// <summary>Published with the committed password reset and session revocation.</summary>
public sealed record UserPasswordResetCompleted(
    string IpAddress,
    string UserAgent) : BaseEvent;
