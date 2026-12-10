namespace BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

public sealed class TaxSnapshot
{
    public const int MaxCodeLength = 50;
    public const int BasisPointsPerHundredPercent = 10_000;

    private TaxSnapshot()
    {
    }

    private TaxSnapshot(TaxPolicyType policyType, string code, int rateBasisPoints)
    {
        if (!Enum.IsDefined(policyType))
        {
            throw new ArgumentOutOfRangeException(nameof(policyType));
        }

        var normalizedCode = code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > MaxCodeLength)
        {
            throw new ArgumentException($"Tax code is required and must not exceed {MaxCodeLength} characters.", nameof(code));
        }

        if (rateBasisPoints is < 0 or > BasisPointsPerHundredPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(rateBasisPoints));
        }

        if (policyType == TaxPolicyType.ExplicitNoTax && rateBasisPoints != 0)
        {
            throw new ArgumentException("An explicit no-tax policy must have a zero rate.", nameof(rateBasisPoints));
        }

        PolicyType = policyType;
        Code = normalizedCode;
        RateBasisPoints = rateBasisPoints;
    }

    public TaxPolicyType PolicyType { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public int RateBasisPoints { get; private set; }

    public static TaxSnapshot NoTax(string code = "NO_TAX") => new(TaxPolicyType.ExplicitNoTax, code, 0);

    public static TaxSnapshot ExplicitRate(string code, int rateBasisPoints) =>
        new(TaxPolicyType.ExplicitRate, code, rateBasisPoints);
}
