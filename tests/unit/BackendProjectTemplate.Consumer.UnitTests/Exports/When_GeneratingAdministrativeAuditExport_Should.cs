using BackendProjectTemplate.Consumer.Exports;
using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.Extensions.Options;
using Shouldly;
using System.Text;

namespace BackendProjectTemplate.Consumer.UnitTests.Exports;

public sealed class When_GeneratingAdministrativeAuditExport_Should
{
    [Fact]
    public async Task StreamMoreThanTenThousandRowsWithoutTruncation()
    {
        var repository = Substitute.For<IAdministrativeAuditReadModelRepository>();
        var occurredAtUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var firstBatch = Enumerable.Range(0, 10_000).Select(index => Row(index, occurredAtUtc)).ToList();
        var secondBatch = new List<AdministrativeAuditExportRow> { Row(10_000, occurredAtUtc.AddSeconds(-1)) };
        var batches = new Queue<IReadOnlyList<AdministrativeAuditExportRow>>(
            [firstBatch, secondBatch, Array.Empty<AdministrativeAuditExportRow>()]);
        repository.ListExportBatchAsync(Arg.Any<AdministrativeAuditExportBatchRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(batches.Dequeue()));
        var generator = new AdministrativeAuditExportGenerator(
            repository,
            Options.Create(new ExportOptions
            {
                GenerationBatchSize = 10_000,
                MaximumTemporaryFileSizeBytes = 104_857_600
            }));
        var export = ExportRequest.Create(
            ExportType.AdministrativeAudit,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            "admin@example.com",
            ExportParametersSerializer.Serialize(new AdministrativeAuditExportParameters(
                null, null, null, null, null, null, null, null, null,
                occurredAtUtc, new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"))),
            occurredAtUtc, occurredAtUtc.AddHours(1));
        await using var output = new MemoryStream();

        var result = await generator.GenerateAsync(export, output, CancellationToken.None);

        result.RecordCount.ShouldBe(10_001);
        output.Position = 0;
        using var reader = new StreamReader(output, Encoding.UTF8, leaveOpen: true);
        var csv = await reader.ReadToEndAsync();
        (csv.Split("correlation-", StringSplitOptions.None).Length - 1).ShouldBe(10_001);
        csv.ShouldContain("'=formula");
    }

    private static AdministrativeAuditExportRow Row(int index, DateTimeOffset occurredAtUtc) =>
        new(
            Guid.CreateVersion7(), occurredAtUtc, Guid.CreateVersion7(), index == 0 ? "=formula" : $"Admin {index}",
            "users.locked", "User", Guid.CreateVersion7(), "Target, quoted", "Line 1\r\nLine 2", null,
            $"correlation-{index}");
}
