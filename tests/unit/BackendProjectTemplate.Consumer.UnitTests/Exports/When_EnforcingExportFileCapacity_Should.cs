using BackendProjectTemplate.Consumer.Exports;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Exports;

public sealed class When_EnforcingExportFileCapacity_Should
{
    [Fact]
    public async Task FailBeforeWritingPastTheConfiguredLimit()
    {
        await using var destination = new MemoryStream();
        await using var stream = new MaximumLengthWriteStream(destination, 4);

        await stream.WriteAsync(new byte[] { 1, 2, 3, 4 });
        await Should.ThrowAsync<ExportResourceLimitExceededException>(() =>
            stream.WriteAsync(new byte[] { 5 }).AsTask());

        destination.Length.ShouldBe(4);
    }

    [Fact]
    public void RejectSetLengthAttemptsThatBypassTheLimit()
    {
        using var destination = new MemoryStream();
        using var stream = new MaximumLengthWriteStream(destination, 4);

        Should.Throw<ExportResourceLimitExceededException>(() => stream.SetLength(5));

        destination.Length.ShouldBe(0);
    }
}
