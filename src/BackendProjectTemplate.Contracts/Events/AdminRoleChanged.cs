namespace BackendProjectTemplate.Contracts.Events;

/// <summary>
/// Published in the same transaction as a committed administrative role assignment or removal. Not published
/// when the request changed nothing. <see cref="BaseEvent.StakeholderId"/> is the affected user's stakeholder.
/// </summary>
public sealed record AdminRoleChanged : BaseEvent
{
    public Guid TargetUserId { get; init; }
    public Guid ActorUserId { get; init; }
    public string RoleName { get; init; } = string.Empty;
    public string ChangeKind { get; init; } = string.Empty;
}
