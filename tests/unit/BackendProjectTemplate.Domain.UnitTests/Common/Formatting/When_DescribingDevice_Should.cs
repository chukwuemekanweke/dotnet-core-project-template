using BackendProjectTemplate.Domain.Authentication.Services;
using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Formatting;

public sealed class When_DescribingDevice_Should
{
    [Theory]
    [InlineData("Chrome", "macOS", "en", "Chrome on macOS")]
    [InlineData("Chrome", "macOS", "fr", "Chrome sur macOS")]
    [InlineData("Firefox", null, "en", "Firefox")]
    [InlineData(null, "Android", "en", "Android")]
    [InlineData(" ", null, "en", null)]
    public void DescribeBrowserAndPlatform(string? browser, string? platform, string language, string? expected)
    {
        DeviceDescriptionFormatter.Describe(new UserAgentInfo(null, platform, browser), language).ShouldBe(expected);
    }
}
