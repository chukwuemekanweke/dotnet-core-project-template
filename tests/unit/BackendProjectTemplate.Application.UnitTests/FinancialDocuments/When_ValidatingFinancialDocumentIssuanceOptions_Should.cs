using BackendProjectTemplate.Application.FinancialDocuments;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments;

public sealed class When_ValidatingFinancialDocumentIssuanceOptions_Should
{
    [Fact]
    public void AcceptACompleteProfile()
    {
        Should.NotThrow(Complete().Validate);
    }

    [Fact]
    public void RequireAnApprovedTaxPolicy()
    {
        var options = Complete();
        options.ExplicitNoTaxApproved = false;

        Should.Throw<InvalidOperationException>(options.Validate).Message.ShouldContain("ExplicitNoTaxApproved");
    }

    [Theory]
    [InlineData(null, "NG")]
    [InlineData("Project Issuer Ltd", null)]
    [InlineData("Project Issuer Ltd", "Nigeria")]
    public void RequireAValidIssuer(string? name, string? countryCode)
    {
        var options = Complete();
        options.IssuerName = name;
        options.IssuerCountryCode = countryCode;

        Should.Throw<InvalidOperationException>(options.Validate).Message.ShouldContain(FinancialDocumentIssuanceOptions.SectionName);
    }

    private static FinancialDocumentIssuanceOptions Complete() => new()
    {
        IssuerName = "Project Issuer Ltd",
        IssuerCountryCode = "NG",
        ExplicitNoTaxApproved = true
    };
}
