using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// Resolves who issues an automatic document, to whom, and under which tax policy. Issuer resolution is all-or-nothing
/// per legal entity: a tenant settings record (enabled or explicitly disabled) always wins, and only a tenant with no
/// record falls back to the project profile, so identity fields from two entities are never mixed. Any missing or
/// invalid configuration defers issuance (returns null) and is logged without addresses, tax ids or payloads.
/// </summary>
public sealed class FinancialDocumentIssuanceContextResolver(
    IRepository<TenantFinancialDocumentSettings> settingsRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<Country> countryRepository,
    IStakeholderReadModelRepository stakeholderRepository,
    IOptions<FinancialDocumentIssuanceOptions> projectOptions,
    ILogger<FinancialDocumentIssuanceContextResolver> logger)
{
    /// <param name="eligibleFromUtc">
    /// When the business operation began (payment or renewal creation). Operations before the issuer profile's fixed
    /// activation boundary are historical and never receive automatic documents.
    /// </param>
    public async Task<ResolvedContext?> ResolveAsync(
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
            return null;
        }

        if (eligibleFromUtc < profile.Value.ActivatedAtUtc)
        {
            logger.LogDebug(
                "Automatic financial documents are not issued for tenant {TenantId} operations before the activation boundary.",
                tenantId);
            return null;
        }

        if (!profile.Value.ExplicitNoTaxApproved)
        {
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} is deferred because no approved tax policy is configured.",
                tenantId);
            return null;
        }

        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(tenantId, billingAccountId),
            cancellationToken);
        var stakeholder = await stakeholderRepository.GetByStakeholderIdAsync(recipientStakeholderId, cancellationToken);
        if (billingAccount is null || stakeholder?.TenantId != tenantId)
        {
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} and billing account {BillingAccountId} is deferred because the account or recipient could not be resolved.",
                tenantId,
                billingAccountId);
            return null;
        }

        var country = await countryRepository.GetByIdAsync(stakeholder.CountryId, cancellationToken);
        try
        {
            var recipient = DocumentPartySnapshot.Create(
                billingAccount.DisplayName,
                country?.ShortCode ?? string.Empty,
                email: stakeholder.EmailAddress,
                ownerId: billingAccount.Id);
            return new ResolvedContext(
                billingAccount,
                profile.Value.Issuer,
                recipient,
                TaxSnapshot.NoTax(),
                profile.Value.ActivatedAtUtc);
        }
        catch (ArgumentException)
        {
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} and billing account {BillingAccountId} is deferred because the recipient snapshot is invalid (country {CountryId}).",
                tenantId,
                billingAccountId,
                stakeholder.CountryId);
            return null;
        }
    }

    private Profile? ResolveTenantProfile(TenantFinancialDocumentSettings settings)
    {
        if (!settings.Enabled)
        {
            // An explicit tenant opt-out is never bypassed by an enabled project fallback.
            logger.LogInformation(
                "Automatic financial documents are disabled by tenant settings for tenant {TenantId}.",
                settings.TenantId);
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
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} is deferred because its configured issuer profile is invalid.",
                settings.TenantId);
            return null;
        }
    }

    private Profile? ResolveProjectProfile(Guid tenantId)
    {
        var options = projectOptions.Value;
        if (!options.Enabled)
        {
            logger.LogInformation(
                "Automatic financial documents are disabled for tenant {TenantId}: no tenant settings and the project fallback is disabled.",
                tenantId);
            return null;
        }

        if (!options.AutomaticIssuanceStartsAtUtc.HasValue)
        {
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} is deferred because the enabled project fallback has no activation boundary.",
                tenantId);
            return null;
        }

        try
        {
            var issuer = DocumentPartySnapshot.Create(
                options.IssuerName ?? string.Empty,
                options.IssuerCountryCode ?? string.Empty,
                options.IssuerAddressLine1,
                options.IssuerAddressLine2,
                options.IssuerCity,
                options.IssuerRegion,
                options.IssuerPostalCode,
                options.IssuerEmail,
                options.IssuerPhone,
                options.IssuerTaxIdentifier);
            return new Profile(options.AutomaticIssuanceStartsAtUtc.Value, issuer, options.ExplicitNoTaxApproved);
        }
        catch (ArgumentException)
        {
            logger.LogError(
                "Financial-document issuance for tenant {TenantId} is deferred because the project issuer fallback is invalid.",
                tenantId);
            return null;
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
