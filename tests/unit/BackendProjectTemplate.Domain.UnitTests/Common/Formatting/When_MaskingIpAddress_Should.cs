using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Formatting;

public sealed class When_MaskingIpAddress_Should
{
    [Theory]
    [InlineData("102.89.34.7", "102.89.x.x")]
    [InlineData("::ffff:102.89.34.7", "102.89.x.x")]
    [InlineData("2001:db8:85a3::8a2e:370:7334", "2001:db8:85a3:x:x:x:x:x")]
    public void KeepOnlyTheNetworkPrefix(string ipAddress, string expected)
    {
        IpAddressMasker.Mask(ipAddress).ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-ip")]
    public void ReturnNullWhenTheAddressCannotBeParsed(string? ipAddress)
    {
        IpAddressMasker.Mask(ipAddress).ShouldBeNull();
    }
}
