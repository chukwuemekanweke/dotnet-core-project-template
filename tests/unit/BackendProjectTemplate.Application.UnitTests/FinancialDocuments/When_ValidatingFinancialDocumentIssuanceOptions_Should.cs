using BackendProjectTemplate.Application.FinancialDocuments;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments;

public sealed class When_ValidatingFinancialDocumentIssuanceOptions_Should
{
    [Fact]
    public void RequireNothingWhenDisabled()
    {
        Should.NotThrow(new FinancialDocumentIssuanceOptions { Enabled = false }.Validate);
    }

    [Fact]
    public void AcceptACompleteEnabledProfile()
    {
        Should.NotThrow(Complete().Validate);
    }

    [Fact]
    public void RequireAnActivationBoundaryWhenEnabled()
    {
        var options = Complete();
        options.AutomaticIssuanceStartsAtUtc = null;

        Should.Throw<InvalidOperationException>(options.Validate).Message.ShouldContain("AutomaticIssuanceStartsAtUtc");
    }

    [Fact]
    public void RequireAnApprovedTaxPolicyWhenEnabled()
    {
        var options = Complete();
        options.ExplicitNoTaxApproved = false;

        Should.Throw<InvalidOperationException>(options.Validate).Message.ShouldContain("ExplicitNoTaxApproved");
    }

    [Theory]
    [InlineData(null, "NG")]
    [InlineData("Project Issuer Ltd", null)]
    [InlineData("Project Issuer Ltd", "Nigeria")]
    public void RequireAValidIssuerWhenEnabled(string? name, string? countryCode)
    {
        var options = Complete();
        options.IssuerName = name;
        options.IssuerCountryCode = countryCode;

        Should.Throw<InvalidOperationException>(options.Validate).Message.ShouldContain(FinancialDocumentIssuanceOptions.SectionName);
    }

    private static FinancialDocumentIssuanceOptions Complete() => new()
    {
        Enabled = true,
        AutomaticIssuanceStartsAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        IssuerName = "Project Issuer Ltd",
        IssuerCountryCode = "NG",
        ExplicitNoTaxApproved = true
    };
}
