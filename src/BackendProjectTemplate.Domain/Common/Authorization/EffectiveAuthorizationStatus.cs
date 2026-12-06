namespace BackendProjectTemplate.Domain.Common.Authorization;

public enum EffectiveAuthorizationStatus
{
    /// <summary>The account is eligible; its administrative roles and permissions were resolved (possibly empty).</summary>
    Resolved = 1,

    /// <summary>The account is missing, deleted or administratively locked; no authorization applies.</summary>
    AccountUnavailable = 2
}
