namespace BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

public sealed class TaxSnapshot
{
    public const int MaxCodeLength = 50;
    public const int PercentagePrecision = 9;
    public const int PercentageScale = 4;

    private TaxSnapshot()
    {
    }

    private TaxSnapshot(TaxPolicyType policyType, string code, decimal percentageRate)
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

        if (percentageRate is < 0 or > 100 || decimal.Round(percentageRate, PercentageScale) != percentageRate)
        {
            throw new ArgumentOutOfRangeException(
                nameof(percentageRate),
                $"Tax percentage must be between 0 and 100 with at most {PercentageScale} decimal places.");
        }

        if (policyType == TaxPolicyType.ExplicitNoTax && percentageRate != 0)
        {
            throw new ArgumentException("An explicit no-tax policy must have a zero percentage rate.", nameof(percentageRate));
        }

        if (policyType == TaxPolicyType.ExplicitRate && percentageRate <= 0)
        {
            throw new ArgumentException("An explicit tax rate must be greater than zero.", nameof(percentageRate));
        }

        PolicyType = policyType;
        Code = normalizedCode;
        PercentageRate = percentageRate;
    }

    public TaxPolicyType PolicyType { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public decimal PercentageRate { get; private set; }

    public static TaxSnapshot NoTax(string code = "NO_TAX") => new(TaxPolicyType.ExplicitNoTax, code, 0);

    public static TaxSnapshot ExplicitRate(string code, decimal percentageRate) =>
        new(TaxPolicyType.ExplicitRate, code, percentageRate);
}
