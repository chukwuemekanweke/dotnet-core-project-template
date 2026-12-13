using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class ExportRequestConfiguration : IEntityTypeConfiguration<ExportRequest>
{
    public void Configure(EntityTypeBuilder<ExportRequest> builder)
    {
        builder.ToTable("ExportRequests", SchemaNames.Exports);
        builder.HasKey(export => export.Id);
        builder.Property(export => export.ParametersJson).HasColumnType("jsonb").IsRequired();
        builder.Property(export => export.RecipientEmail).HasMaxLength(ExportRequest.MaxEmailLength).IsRequired();
        builder.Property(export => export.ObjectKey).HasMaxLength(ExportRequest.MaxObjectKeyLength);
        builder.Property(export => export.StorageProviderKey).HasMaxLength(ExportRequest.MaxProviderKeyLength);
        builder.Property(export => export.FileName).HasMaxLength(ExportRequest.MaxFileNameLength);
        builder.Property(export => export.ContentType).HasMaxLength(ExportRequest.MaxContentTypeLength);
        builder.Property(export => export.FailureCode).HasMaxLength(ExportRequest.MaxFailureCodeLength);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasIndex(export => new { export.RequestedByStakeholderId, export.RequestedAtUtc });
        builder.HasIndex(export => new { export.RequestedByStakeholderId, export.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName(ExportPersistenceConstraints.RequesterIdempotencyUniqueIndexName);
        builder.HasIndex(export => new { export.Status, export.RequestExpiresAtUtc });
        builder.HasIndex(export => new { export.Status, export.ExpiresAtUtc });
        builder.HasIndex(export => new { export.Status, export.ProcessingLeaseExpiresAtUtc });
    }
}
