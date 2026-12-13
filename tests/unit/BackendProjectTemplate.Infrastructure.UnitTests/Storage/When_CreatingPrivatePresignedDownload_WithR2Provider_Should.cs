using Amazon.S3;
using Amazon.S3.Model;
using BackendProjectTemplate.Domain.Common.Storage;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Storage;

public sealed class When_CreatingPrivatePresignedDownload_WithR2Provider_Should
{
    [Fact]
    public async Task SignScopedGetAgainstThePrivateBucket()
    {
        var context = new CloudflareR2ProviderTestContext();
        GetPreSignedUrlRequest? capturedRequest = null;
        context.Client.GetPreSignedURLAsync(Arg.Do<GetPreSignedUrlRequest>(request => capturedRequest = request))
            .Returns("https://account.r2.cloudflarestorage.com/private-bucket/key?signature=secret");
        var expiresAtUtc = new DateTimeOffset(2026, 12, 13, 13, 50, 0, TimeSpan.Zero);

        var result = await context.CreateProvider().CreatePrivatePresignedDownloadAsync(
            new ObjectStoragePresignedDownloadRequest(
                "exports/administrative-audit/export.csv", "cloudflare_r2", expiresAtUtc,
                "administrative-audit.csv", "text/csv"),
            CancellationToken.None);

        capturedRequest.ShouldNotBeNull();
        capturedRequest.BucketName.ShouldBe("private-bucket");
        capturedRequest.Key.ShouldBe("backend-template/exports/administrative-audit/export.csv");
        capturedRequest.Verb.ShouldBe(HttpVerb.GET);
        capturedRequest.Expires.ShouldBe(expiresAtUtc.UtcDateTime);
        capturedRequest.ResponseHeaderOverrides.ContentDisposition.ShouldBe("attachment; filename=\"administrative-audit.csv\"");
        result.ExpiresAtUtc.ShouldBe(expiresAtUtc);
    }
}
