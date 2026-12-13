using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.UnitTests.Exports;

public sealed class When_ManagingExportRequestLifecycle_Should
{
    [Fact]
    public void FenceCompletionToTheCurrentProcessingAttempt()
    {
        var requestedAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var export = Create(requestedAtUtc);
        var token = export.Claim(requestedAtUtc.AddMinutes(1), TimeSpan.FromMinutes(30));

        Should.Throw<InvalidOperationException>(() => export.Complete(
            Guid.CreateVersion7(), "exports/a.csv", "cloudflare_r2", "a.csv", "text/csv", 10, 1,
            requestedAtUtc.AddMinutes(2), requestedAtUtc.AddDays(7)));

        export.Complete(
            token, "exports/a.csv", "cloudflare_r2", "a.csv", "text/csv", 10, 1,
            requestedAtUtc.AddMinutes(2), requestedAtUtc.AddDays(7));
        export.Status.ShouldBe(ExportStatus.Completed);
        export.RecordCount.ShouldBe(1);
    }

    [Fact]
    public void RecoverOnlyAnExpiredProcessingLease()
    {
        var requestedAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var export = Create(requestedAtUtc);
        export.Claim(requestedAtUtc, TimeSpan.FromMinutes(5));

        Should.Throw<InvalidOperationException>(() => export.RecoverStaleProcessing(requestedAtUtc.AddMinutes(4)));
        export.RecoverStaleProcessing(requestedAtUtc.AddMinutes(6));
        export.Status.ShouldBe(ExportStatus.Pending);
        export.ProcessingToken.ShouldBeNull();
    }

    [Fact]
    public void StartFileRetentionWhenGenerationCompletes()
    {
        var requestedAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var export = Create(requestedAtUtc);
        var token = export.Claim(requestedAtUtc, TimeSpan.FromMinutes(30));
        var completedAtUtc = requestedAtUtc.AddMinutes(5);
        var expiresAtUtc = completedAtUtc.AddDays(7);

        export.Complete(
            token, "exports/a.csv", "cloudflare_r2", "a.csv", "text/csv", 10, 1,
            completedAtUtc, expiresAtUtc);

        export.ExpiresAtUtc.ShouldBe(expiresAtUtc);
        export.IsExpired(expiresAtUtc.AddTicks(-1)).ShouldBeFalse();
        export.IsExpired(expiresAtUtc).ShouldBeTrue();
    }

    [Fact]
    public void RejectAndExpireAnElapsedPendingRequest()
    {
        var requestedAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var export = Create(requestedAtUtc);
        var expiredAtUtc = requestedAtUtc.AddHours(1);

        Should.Throw<InvalidOperationException>(() =>
            export.Claim(expiredAtUtc, TimeSpan.FromMinutes(30)));
        export.MarkExpired(expiredAtUtc);

        export.Status.ShouldBe(ExportStatus.Expired);
    }

    private static ExportRequest Create(DateTimeOffset requestedAtUtc) =>
        ExportRequest.Create(
            ExportType.AdministrativeAudit,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "admin@example.com",
            ExportParametersSerializer.Serialize(new AdministrativeAuditExportParameters(
                null, null, null, null, null, null, null, null, null,
                requestedAtUtc, new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"))),
            requestedAtUtc, requestedAtUtc.AddHours(1));
}
