namespace BackendProjectTemplate.WebAPI.Features.Kyc;

/// <summary>Published <c>code</c> values for KYC verification errors. Never rename or reuse a value.</summary>
public static class KycErrorCodes
{
    public const string KycAlreadyVerified = "kyc_already_verified";
    public const string KycProfileIncomplete = "kyc_profile_incomplete";
    public const string KycProviderUnavailable = "kyc_provider_unavailable";
    public const string KycVerificationNotFound = "kyc_verification_not_found";
}
