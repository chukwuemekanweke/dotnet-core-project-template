using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class ExportStorageAttemptConfiguration : IEntityTypeConfiguration<ExportStorageAttempt>
{
    public void Configure(EntityTypeBuilder<ExportStorageAttempt> builder)
    {
        builder.ToTable("ExportStorageAttempts", SchemaNames.Exports);
        builder.HasKey(attempt => attempt.Id);
        builder.Property(attempt => attempt.ObjectKey).HasMaxLength(ExportRequest.MaxObjectKeyLength).IsRequired();
        builder.Property(attempt => attempt.StorageProviderKey).HasMaxLength(ExportRequest.MaxProviderKeyLength).IsRequired();
        builder.Property(attempt => attempt.LastCleanupFailureCode).HasMaxLength(ExportRequest.MaxFailureCodeLength);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasIndex(attempt => attempt.ProcessingToken).IsUnique();
        builder.HasIndex(attempt => new { attempt.CommittedAtUtc, attempt.CleanedAtUtc, attempt.CleanupAfterUtc });
        builder.HasIndex(attempt => attempt.ExportRequestId);
    }
}
