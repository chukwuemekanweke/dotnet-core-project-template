namespace BackendProjectTemplate.Contracts.Events;

public sealed record UserSignInSuccessful(
    string IpAddress,
    string UserAgent) : BaseEvent
{
    /// <summary>One of <see cref="UserSignInMethods"/>; absent on messages from older producers.</summary>
    public string? SignInMethod { get; init; }
}
