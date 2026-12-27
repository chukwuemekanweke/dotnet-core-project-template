using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Jobs.FinancialDocuments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.Jobs.UnitTests.FinancialDocuments;

public sealed class When_ValidatingFinancialDocumentReconciliationOptions_Should
{
    private const string Section = FinancialDocumentReconciliationOptions.SectionName;

    private static readonly Dictionary<string, string?> ValidSection = new()
    {
        [$"{Section}:Enabled"] = "true",
        [$"{Section}:BatchSize"] = "50",
        [$"{Section}:PollInterval"] = "00:15:00",
        [$"{Section}:SettleDelay"] = "00:15:00",
        [$"{Section}:LookBack"] = "14.00:00:00",
        [$"{Section}:RecheckDelay"] = "06:00:00",
        [$"{Section}:MaxRequests"] = "5",
        [$"{FinancialDocumentIssuanceOptions.SectionName}:IssuerName"] = "BackendProjectTemplate",
        [$"{FinancialDocumentIssuanceOptions.SectionName}:IssuerCountryCode"] = "NG",
        [$"{FinancialDocumentIssuanceOptions.SectionName}:ExplicitNoTaxApproved"] = "true"
    };

    [Fact]
    public void AcceptTheShippedJobsConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: false)
            .Build();

        Should.NotThrow(() => new ServiceCollection().AddFinancialDocumentReconciliation(configuration));
    }

    [Fact]
    public void AcceptACompleteConfigurationAndMapItToThePolicy()
    {
        var options = Bind(ValidSection);

        Should.NotThrow(options.Validate);
        var policy = options.ToPolicy();
        policy.BatchSize.ShouldBe(50);
        policy.LookBack.ShouldBe(TimeSpan.FromDays(14));
        policy.SettleDelay.ShouldBe(TimeSpan.FromMinutes(15));
        policy.RecheckDelay.ShouldBe(TimeSpan.FromHours(6));
        policy.MaxRequests.ShouldBe(5);
    }

    [Fact]
    public void RejectAMissingSection()
    {
        var configuration = new ConfigurationBuilder().Build();

        var exception = Should.Throw<InvalidOperationException>(
            () => new ServiceCollection().AddFinancialDocumentReconciliation(configuration));

        exception.Message.ShouldContain(Section);
    }

    [Theory]
    [InlineData("Enabled")]
    [InlineData("BatchSize")]
    [InlineData("PollInterval")]
    [InlineData("SettleDelay")]
    [InlineData("LookBack")]
    [InlineData("RecheckDelay")]
    [InlineData("MaxRequests")]
    public void RejectAMissingValue(string name)
    {
        var values = new Dictionary<string, string?>(ValidSection);
        values.Remove($"{Section}:{name}");

        Should.Throw<InvalidOperationException>(() => Bind(values).Validate()).Message.ShouldContain(name);
    }

    [Theory]
    [InlineData("BatchSize", "0")]
    [InlineData("BatchSize", "-1")]
    [InlineData("PollInterval", "00:00:00")]
    [InlineData("LookBack", "00:00:00")]
    [InlineData("SettleDelay", "-00:01:00")]
    [InlineData("SettleDelay", "14.00:00:00")]
    [InlineData("RecheckDelay", "00:00:00")]
    [InlineData("MaxRequests", "0")]
    public void RejectAnInvalidValue(string name, string value)
    {
        var values = new Dictionary<string, string?>(ValidSection) { [$"{Section}:{name}"] = value };

        Should.Throw<InvalidOperationException>(() => Bind(values).Validate()).Message.ShouldContain(name);
    }

    [Fact]
    public void RequireNothingElseWhenExplicitlyDisabled()
    {
        var options = Bind(new Dictionary<string, string?> { [$"{Section}:Enabled"] = "false" });

        Should.NotThrow(options.Validate);
    }

    [Fact]
    public void HonourAnEnvironmentOverride()
    {
        const string prefix = "BPT_FINDOC_RECON_TEST_";
        var variable = $"{prefix}{Section.Replace(":", "__", StringComparison.Ordinal)}__MaxRequests";
        Environment.SetEnvironmentVariable(variable, "0");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(ValidSection)
                .AddEnvironmentVariables(prefix)
                .Build();

            Should.Throw<InvalidOperationException>(
                () => new ServiceCollection().AddFinancialDocumentReconciliation(configuration)).Message.ShouldContain("MaxRequests");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Fact]
    public void RejectAnIncompleteIssuanceFallback()
    {
        var values = new Dictionary<string, string?>(ValidSection)
        {
            [$"{FinancialDocumentIssuanceOptions.SectionName}:IssuerName"] = null
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddFinancialDocumentReconciliation(configuration))
            .Message.ShouldContain(FinancialDocumentIssuanceOptions.SectionName);
    }

    private static FinancialDocumentReconciliationOptions Bind(Dictionary<string, string?> values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build()
            .GetSection(Section)
            .Get<FinancialDocumentReconciliationOptions>()
            .ShouldNotBeNull();
}
