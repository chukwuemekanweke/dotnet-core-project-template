using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Microsoft.Extensions.Logging.Abstractions;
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

        var context = await ResolveAsync();

        context.ShouldNotBeNull().Issuer.Name.ShouldBe("Tenant Issuer Ltd");
        context.Recipient.CountryCode.ShouldBe("NG");
        context.Recipient.OwnerId.ShouldBe(_account.Id);
    }

    [Fact]
    public async Task NeverBypassAnExplicitTenantOptOut()
    {
        UseTenantSettings(enabled: false, "Tenant Issuer Ltd");

        (await ResolveAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task FallBackToTheProjectProfileWithoutTenantSettings()
    {
        (await ResolveAsync()).ShouldNotBeNull().Issuer.Name.ShouldBe("Project Issuer Ltd");
    }

    [Fact]
    public async Task DeferWhenTheProjectFallbackIsDisabledOrIncomplete()
    {
        _projectOptions.Enabled = false;
        (await ResolveAsync()).ShouldBeNull();

        _projectOptions.Enabled = true;
        _projectOptions.AutomaticIssuanceStartsAtUtc = null;
        (await ResolveAsync()).ShouldBeNull();

        _projectOptions.AutomaticIssuanceStartsAtUtc = Boundary;
        _projectOptions.IssuerCountryCode = "Nigeria";
        (await ResolveAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task DeferWithoutAnApprovedTaxPolicy()
    {
        _projectOptions.ExplicitNoTaxApproved = false;

        (await ResolveAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task IgnoreOperationsBeforeTheActivationBoundary()
    {
        (await ResolveAsync(Boundary.AddTicks(-1))).ShouldBeNull();
        (await ResolveAsync(Boundary)).ShouldNotBeNull();
    }

    [Fact]
    public async Task DeferWhenTheRecipientBelongsToAnotherTenant()
    {
        _stakeholderRepository.GetByStakeholderIdAsync(_stakeholderId, Arg.Any<CancellationToken>())
            .Returns(Stakeholder(Guid.CreateVersion7(), Guid.CreateVersion7()));

        (await ResolveAsync()).ShouldBeNull();
    }

    private Task<FinancialDocumentIssuanceContextResolver.ResolvedContext?> ResolveAsync(DateTimeOffset? eligibleFromUtc = null) =>
        new FinancialDocumentIssuanceContextResolver(
                _settingsRepository,
                _accountRepository,
                _countryRepository,
                _stakeholderRepository,
                Options.Create(_projectOptions),
                NullLogger<FinancialDocumentIssuanceContextResolver>.Instance)
            .ResolveAsync(_tenantId, _account.Id, _stakeholderId, eligibleFromUtc ?? Now, CancellationToken.None);

    private void UseTenantSettings(bool enabled, string issuerName) =>
        _settingsRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<TenantFinancialDocumentSettings>>(), Arg.Any<CancellationToken>())
            .Returns(TenantFinancialDocumentSettings.Create(_tenantId, enabled, Boundary, Party(issuerName), true));

    private StakeholderReadModel Stakeholder(Guid tenantId, Guid countryId) =>
        new(_stakeholderId, Guid.CreateVersion7(), "customer@example.com", tenantId, countryId, Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
}
