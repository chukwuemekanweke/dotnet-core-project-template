using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Microsoft.Extensions.Options;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments;

public sealed class When_ResolvingIssuanceContext_Should
{
    private static readonly DateTimeOffset Boundary = Now.AddDays(-30);

    private readonly IRepository<TenantFinancialDocumentSettings> _settingsRepository = Substitute.For<IRepository<TenantFinancialDocumentSettings>>();
    private readonly IRepository<BillingAccount> _accountRepository = Substitute.For<IRepository<BillingAccount>>();
    private readonly IRepository<Country> _countryRepository = Substitute.For<IRepository<Country>>();
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly Guid _stakeholderId = Guid.CreateVersion7();
    private readonly BillingAccount _account;
    private readonly FinancialDocumentIssuanceOptions _projectOptions = new()
    {
        Enabled = true,
        AutomaticIssuanceStartsAtUtc = Boundary,
        IssuerName = "Project Issuer Ltd",
        IssuerCountryCode = "NG",
        ExplicitNoTaxApproved = true
    };

    public When_ResolvingIssuanceContext_Should()
    {
        _account = StakeholderAccount(_tenantId, _stakeholderId);
        var country = Country.Create("Nigeria", "NG", "+234", "https://example.com/ng.svg");
        _accountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>()).Returns(_account);
        _countryRepository.GetByIdAsync(country.Id, Arg.Any<CancellationToken>()).Returns(country);
        _stakeholderRepository.GetByStakeholderIdAsync(_stakeholderId, Arg.Any<CancellationToken>())
            .Returns(Stakeholder(_tenantId, country.Id));
    }

    [Fact]
    public async Task PreferTenantSettingsOverTheProjectFallback()
    {
        UseTenantSettings(enabled: true, "Tenant Issuer Ltd");

        var resolution = await ResolveAsync();

        resolution.Status.ShouldBe(FinancialDocumentIssuanceStatus.Resolved);
        var context = resolution.Context.ShouldNotBeNull();
        context.Issuer.Name.ShouldBe("Tenant Issuer Ltd");
        context.Recipient.CountryCode.ShouldBe("NG");
        context.Recipient.OwnerId.ShouldBe(_account.Id);
    }

    [Fact]
    public async Task ReportAnExplicitTenantOptOutAsDisabled()
    {
        UseTenantSettings(enabled: false, "Tenant Issuer Ltd");

        (await ResolveAsync()).ShouldBe(FinancialDocumentIssuanceResolution.Disabled);
    }

    [Fact]
    public async Task FallBackToTheProjectProfileWithoutTenantSettings()
    {
        (await ResolveAsync()).Context.ShouldNotBeNull().Issuer.Name.ShouldBe("Project Issuer Ltd");
    }

    [Fact]
    public async Task ReportADisabledProjectFallbackAsDisabled()
    {
        _projectOptions.Enabled = false;

        (await ResolveAsync()).ShouldBe(FinancialDocumentIssuanceResolution.Disabled);
    }

    [Fact]
    public async Task FailWhenTheEnabledProjectFallbackIsIncomplete()
    {
        _projectOptions.AutomaticIssuanceStartsAtUtc = null;
        await Should.ThrowAsync<FinancialDocumentIssuanceException>(() => ResolveAsync());

        _projectOptions.AutomaticIssuanceStartsAtUtc = Boundary;
        _projectOptions.IssuerCountryCode = "Nigeria";
        await Should.ThrowAsync<FinancialDocumentIssuanceException>(() => ResolveAsync());
    }

    [Fact]
    public async Task FailWithoutAnApprovedTaxPolicy()
    {
        _projectOptions.ExplicitNoTaxApproved = false;

        var exception = await Should.ThrowAsync<FinancialDocumentIssuanceException>(() => ResolveAsync());

        exception.Message.ShouldContain(_tenantId.ToString());
    }

    [Fact]
    public async Task ExcludeOperationsBeforeTheActivationBoundary()
    {
        (await ResolveAsync(Boundary.AddTicks(-1))).ShouldBe(FinancialDocumentIssuanceResolution.BeforeActivationBoundary);
        (await ResolveAsync(Boundary)).Status.ShouldBe(FinancialDocumentIssuanceStatus.Resolved);
    }

    [Fact]
    public async Task ExcludeHistoricalOperationsEvenWhenTheConfigurationIsIncomplete()
    {
        _projectOptions.ExplicitNoTaxApproved = false;

        (await ResolveAsync(Boundary.AddDays(-1))).ShouldBe(FinancialDocumentIssuanceResolution.BeforeActivationBoundary);
    }

    [Fact]
    public async Task FailWhenTheRecipientBelongsToAnotherTenant()
    {
        _stakeholderRepository.GetByStakeholderIdAsync(_stakeholderId, Arg.Any<CancellationToken>())
            .Returns(Stakeholder(Guid.CreateVersion7(), Guid.CreateVersion7()));

        await Should.ThrowAsync<FinancialDocumentIssuanceException>(() => ResolveAsync());
    }

    [Fact]
    public async Task FailWhenTheBillingAccountIsMissing()
    {
        _accountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>())
            .Returns((BillingAccount?)null);

        await Should.ThrowAsync<FinancialDocumentIssuanceException>(() => ResolveAsync());
    }

    private Task<FinancialDocumentIssuanceResolution> ResolveAsync(DateTimeOffset? eligibleFromUtc = null) =>
        new FinancialDocumentIssuanceContextResolver(
                _settingsRepository,
                _accountRepository,
                _countryRepository,
                _stakeholderRepository,
                Options.Create(_projectOptions))
            .ResolveAsync(_tenantId, _account.Id, _stakeholderId, eligibleFromUtc ?? Now, CancellationToken.None);

    private void UseTenantSettings(bool enabled, string issuerName) =>
        _settingsRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<TenantFinancialDocumentSettings>>(), Arg.Any<CancellationToken>())
            .Returns(TenantFinancialDocumentSettings.Create(_tenantId, enabled, Boundary, Party(issuerName), true));

    private StakeholderReadModel Stakeholder(Guid tenantId, Guid countryId) =>
        new(_stakeholderId, Guid.CreateVersion7(), "customer@example.com", tenantId, countryId, Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
}
