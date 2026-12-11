using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// Resolves who issues an automatic document, to whom, and under which tax policy. Issuer resolution is all-or-nothing
/// per legal entity: a tenant settings record (enabled or explicitly disabled) always wins, and only a tenant with no
/// record falls back to the project profile, so identity fields from two entities are never mixed.
/// <para>
/// Disabled issuance and operations before the activation boundary are documented exclusions. Everything else that
/// prevents an eligible operation from being documented (missing boundary, invalid issuer, no approved tax policy,
/// missing billing account or recipient, invalid recipient snapshot) throws <see cref="FinancialDocumentIssuanceException"/>.
/// </para>
/// </summary>
public sealed class FinancialDocumentIssuanceContextResolver(
    IRepository<TenantFinancialDocumentSettings> settingsRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<Country> countryRepository,
    IStakeholderReadModelRepository stakeholderRepository,
    IOptions<FinancialDocumentIssuanceOptions> projectOptions)
{
    /// <param name="eligibleFromUtc">
    /// When the business operation began: the payment's creation for wallet top-ups and initial purchases, the
    /// renewal's creation for every document of a renewal. Operations before the issuer profile's fixed activation
    /// boundary are historical and never receive automatic documents.
    /// </param>
    public async Task<FinancialDocumentIssuanceResolution> ResolveAsync(
        Guid tenantId,
        Guid billingAccountId,
        Guid recipientStakeholderId,
        DateTimeOffset eligibleFromUtc,
        CancellationToken cancellationToken)
    {
        var settings = await settingsRepository.FirstOrDefaultAsync(
            new TenantFinancialDocumentSettingsByTenantSpecification(tenantId),
            cancellationToken);
        var profile = settings is not null
            ? ResolveTenantProfile(settings)
            : ResolveProjectProfile(tenantId);
        if (profile is null)
        {
            // An explicit tenant opt-out is never bypassed by an enabled project fallback.
            return FinancialDocumentIssuanceResolution.Disabled;
        }

        if (eligibleFromUtc < profile.Value.ActivatedAtUtc)
        {
            return FinancialDocumentIssuanceResolution.BeforeActivationBoundary;
        }

        if (!profile.Value.ExplicitNoTaxApproved)
        {
            throw new FinancialDocumentIssuanceException(
                $"Financial-document issuance for tenant '{tenantId}' has no approved tax policy.");
        }

        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(tenantId, billingAccountId),
            cancellationToken)
            ?? throw new FinancialDocumentIssuanceException(
                $"Billing account '{billingAccountId}' was not found for tenant '{tenantId}'.");
        var stakeholder = await stakeholderRepository.GetByStakeholderIdAsync(recipientStakeholderId, cancellationToken);
        if (stakeholder is null || stakeholder.TenantId != tenantId)
        {
            throw new FinancialDocumentIssuanceException(
                $"Recipient stakeholder '{recipientStakeholderId}' was not found for tenant '{tenantId}' and billing account '{billingAccountId}'.");
        }

        var country = await countryRepository.GetByIdAsync(stakeholder.CountryId, cancellationToken);
        DocumentPartySnapshot recipient;
        try
        {
            recipient = DocumentPartySnapshot.Create(
                billingAccount.DisplayName,
                country?.ShortCode ?? string.Empty,
                email: stakeholder.EmailAddress,
                ownerId: billingAccount.Id);
        }
        catch (ArgumentException)
        {
            throw new FinancialDocumentIssuanceException(
                $"The recipient snapshot for tenant '{tenantId}' and billing account '{billingAccountId}' is invalid (country '{stakeholder.CountryId}').");
        }

        return FinancialDocumentIssuanceResolution.Resolved(new ResolvedContext(
            billingAccount,
            profile.Value.Issuer,
            recipient,
            TaxSnapshot.NoTax(),
            profile.Value.ActivatedAtUtc));
    }

    private static Profile? ResolveTenantProfile(TenantFinancialDocumentSettings settings)
    {
        if (!settings.Enabled)
        {
            return null;
        }

        try
        {
            // Re-validated on every use: a row edited outside the aggregate must not produce an invalid issuer snapshot.
            var issuer = settings.Issuer ?? throw new ArgumentException("Tenant issuer profile is missing.");
            return new Profile(
                settings.AutomaticIssuanceStartsAtUtc,
                DocumentPartySnapshot.Create(
                    issuer.Name,
                    issuer.CountryCode,
                    issuer.AddressLine1,
                    issuer.AddressLine2,
                    issuer.City,
                    issuer.Region,
                    issuer.PostalCode,
                    issuer.Email,
                    issuer.Phone,
                    issuer.TaxIdentifier,
                    issuer.OwnerId),
                settings.ExplicitNoTaxApproved);
        }
        catch (ArgumentException)
        {
            throw new FinancialDocumentIssuanceException(
                $"The configured issuer profile for tenant '{settings.TenantId}' is invalid.");
        }
    }

    private Profile? ResolveProjectProfile(Guid tenantId)
    {
        var options = projectOptions.Value;
        if (!options.Enabled)
        {
            return null;
        }

        if (!options.AutomaticIssuanceStartsAtUtc.HasValue)
        {
            throw new FinancialDocumentIssuanceException(
                $"The enabled project issuer fallback used by tenant '{tenantId}' has no activation boundary.");
        }

        try
        {
            return new Profile(options.AutomaticIssuanceStartsAtUtc.Value, options.CreateIssuer(), options.ExplicitNoTaxApproved);
        }
        catch (ArgumentException)
        {
            throw new FinancialDocumentIssuanceException(
                $"The project issuer fallback used by tenant '{tenantId}' is invalid.");
        }
    }

    public sealed record ResolvedContext(
        BillingAccount BillingAccount,
        DocumentPartySnapshot Issuer,
        DocumentPartySnapshot Recipient,
        TaxSnapshot Tax,
        DateTimeOffset ActivatedAtUtc);

    private readonly record struct Profile(
        DateTimeOffset ActivatedAtUtc,
        DocumentPartySnapshot Issuer,
        bool ExplicitNoTaxApproved);
}
