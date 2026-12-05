namespace BackendProjectTemplate.WebAPI.Features.Stakeholders;

/// <summary>Published <c>code</c> values for stakeholder profile, preference and avatar errors. Never rename or reuse a value.</summary>
public static class StakeholderErrorCodes
{
    public const string StakeholderNotFound = "stakeholder_not_found";
    public const string InvalidProfile = "invalid_profile";
    public const string UnsupportedPreference = "unsupported_preference";
    public const string InvalidAvatar = "invalid_avatar";
    public const string AvatarUploadNotFound = "avatar_upload_not_found";
    public const string AvatarUploadExpired = "avatar_upload_expired";
    public const string AvatarUploadChanged = "avatar_upload_changed";
}
