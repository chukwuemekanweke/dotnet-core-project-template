namespace BackendProjectTemplate.Domain.FinancialDocuments;

public static class FinancialDocumentNumbers
{
    public const int MaxSeriesLength = 20;
    public const int MaxPublicNumberLength = 50;

    public static string NormalizeSeries(string series)
    {
        var normalized = series.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxSeriesLength ||
            normalized.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
        {
            throw new ArgumentException(
                $"Series is required, must not exceed {MaxSeriesLength} characters, and may contain only ASCII letters, digits, or hyphens.",
                nameof(series));
        }

        return normalized;
    }

    public static string Format(FinancialDocumentType documentType, string series, long sequence)
    {
        if (sequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence));
        }

        var prefix = documentType == FinancialDocumentType.Invoice ? "INV" : "RCT";
        var number = $"{prefix}-{NormalizeSeries(series)}-{sequence:D6}";
        return number.Length <= MaxPublicNumberLength
            ? number
            : throw new ArgumentException($"Formatted document number exceeds {MaxPublicNumberLength} characters.", nameof(series));
    }
}
