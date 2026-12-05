namespace BackendProjectTemplate.WebAPI.Features.Authentication.AdminUsers;

/// <summary>Published <c>code</c> values for administrative user management errors. Never rename or reuse a value.</summary>
public static class AdminUserErrorCodes
{
    public const string UnknownRole = "unknown_role";
    public const string SelfProtection = "admin_self_protection";
    public const string LastAdministrator = "last_administrator";
    public const string IdentityOperationFailed = "identity_operation_failed";
}
