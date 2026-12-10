namespace BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

public sealed class DocumentPartySnapshot
{
    public const int MaxNameLength = 200;
    public const int MaxTextLength = 300;
    public const int MaxCountryCodeLength = 2;

    private DocumentPartySnapshot()
    {
    }

    private DocumentPartySnapshot(
        string name,
        string? addressLine1,
        string? addressLine2,
        string? city,
        string? region,
        string? postalCode,
        string countryCode,
        string? email,
        string? phone,
        string? taxIdentifier,
        Guid? ownerId)
    {
        Name = Required(name, MaxNameLength, nameof(name));
        AddressLine1 = Optional(addressLine1, MaxTextLength, nameof(addressLine1));
        AddressLine2 = Optional(addressLine2, MaxTextLength, nameof(addressLine2));
        City = Optional(city, MaxTextLength, nameof(city));
        Region = Optional(region, MaxTextLength, nameof(region));
        PostalCode = Optional(postalCode, MaxTextLength, nameof(postalCode));
        CountryCode = Required(countryCode, MaxCountryCodeLength, nameof(countryCode)).ToUpperInvariant();
        if (CountryCode.Length != MaxCountryCodeLength || !CountryCode.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException("Country code must be a two-letter ISO 3166-1 alpha-2 code.", nameof(countryCode));
        }

        Email = Optional(email, MaxTextLength, nameof(email));
        Phone = Optional(phone, MaxTextLength, nameof(phone));
        TaxIdentifier = Optional(taxIdentifier, MaxTextLength, nameof(taxIdentifier));
        OwnerId = ownerId == Guid.Empty ? throw new ArgumentException("Owner id cannot be empty.", nameof(ownerId)) : ownerId;
    }

    public string Name { get; private set; } = string.Empty;
    public string? AddressLine1 { get; private set; }
    public string? AddressLine2 { get; private set; }
    public string? City { get; private set; }
    public string? Region { get; private set; }
    public string? PostalCode { get; private set; }
    public string CountryCode { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? TaxIdentifier { get; private set; }
    public Guid? OwnerId { get; private set; }

    public static DocumentPartySnapshot Create(
        string name,
        string countryCode,
        string? addressLine1 = null,
        string? addressLine2 = null,
        string? city = null,
        string? region = null,
        string? postalCode = null,
        string? email = null,
        string? phone = null,
        string? taxIdentifier = null,
        Guid? ownerId = null) =>
        new(name, addressLine1, addressLine2, city, region, postalCode, countryCode, email, phone, taxIdentifier, ownerId);

    internal static DocumentPartySnapshot CopyOf(DocumentPartySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new DocumentPartySnapshot(
            snapshot.Name,
            snapshot.AddressLine1,
            snapshot.AddressLine2,
            snapshot.City,
            snapshot.Region,
            snapshot.PostalCode,
            snapshot.CountryCode,
            snapshot.Email,
            snapshot.Phone,
            snapshot.TaxIdentifier,
            snapshot.OwnerId);
    }

    public bool HasSameValues(DocumentPartySnapshot other) =>
        other is not null &&
        Name == other.Name &&
        AddressLine1 == other.AddressLine1 &&
        AddressLine2 == other.AddressLine2 &&
        City == other.City &&
        Region == other.Region &&
        PostalCode == other.PostalCode &&
        CountryCode == other.CountryCode &&
        Email == other.Email &&
        Phone == other.Phone &&
        TaxIdentifier == other.TaxIdentifier &&
        OwnerId == other.OwnerId;

    private static string Required(string value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentException($"{parameterName} is required and must not exceed {maximumLength} characters.", parameterName);
        }

        return normalized;
    }

    private static string? Optional(string? value, int maximumLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        return normalized.Length <= maximumLength
            ? normalized
            : throw new ArgumentException($"{parameterName} must not exceed {maximumLength} characters.", parameterName);
    }
}
