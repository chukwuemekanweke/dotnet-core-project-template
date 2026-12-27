using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class SubscriptionEntitlementLock(AppDbContext dbContext) : ISubscriptionEntitlementLock
{
    public Task AcquireAsync(Guid billingAccountId, CancellationToken cancellationToken)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(billingAccountId.ToByteArray(), hash);
        var lockId = BinaryPrimitives.ReadInt64BigEndian(hash);

        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({lockId});",
            cancellationToken);
    }
}
