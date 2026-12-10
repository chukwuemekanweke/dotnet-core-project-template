using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_AllocatingDocumentNumbers_Concurrently_Should(ContainersFixture fixture) : IAsyncLifetime
{
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly string _series = $"T{Guid.NewGuid():N}"[..20].ToUpperInvariant();
    private CustomWebApplicationFactory _factory = default!;
    private HttpClient _client = default!;

    [Fact]
    public async Task AllocateUniqueTransactionalSequencesAndReuseRolledBackValue()
    {
        var allocations = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => AllocateAndCommitAsync(FinancialDocumentType.Invoice)));
        allocations.Order().ShouldBe(Enumerable.Range(1, 12).Select(value => (long)value));

        var receiptFirst = await AllocateAndCommitAsync(FinancialDocumentType.Receipt);
        receiptFirst.ShouldBe(1);

        var rolledBack = await AllocateAndRollbackAsync();
        var committedAfterRollback = await AllocateAndCommitAsync(FinancialDocumentType.Invoice);
        rolledBack.ShouldBe(13);
        committedAfterRollback.ShouldBe(13);
    }

    [Fact]
    public async Task HonorCancellationBeforeAllocating()
    {
        using var scope = _factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var allocator = scope.ServiceProvider.GetRequiredService<IFinancialDocumentNumberAllocator>();
        await using var transaction = await unitOfWork.BeginTransactionAsync();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() =>
            allocator.AllocateAsync(_tenantId, FinancialDocumentType.Invoice, _series, cancellation.Token));
    }

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory(fixture.PostgresConnectionString, fixture.RedisConnectionString);
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.FinancialDocumentNumberSequences
                .Where(sequence => sequence.TenantId == _tenantId)
                .ExecuteDeleteAsync();
        }

        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<long> AllocateAndCommitAsync(FinancialDocumentType documentType)
    {
        using var scope = _factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var allocator = scope.ServiceProvider.GetRequiredService<IFinancialDocumentNumberAllocator>();
        await using var transaction = await unitOfWork.BeginTransactionAsync();
        var value = await allocator.AllocateAsync(_tenantId, documentType, _series, CancellationToken.None);
        await transaction.CommitAsync();
        return value;
    }

    private async Task<long> AllocateAndRollbackAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var allocator = scope.ServiceProvider.GetRequiredService<IFinancialDocumentNumberAllocator>();
        await using var transaction = await unitOfWork.BeginTransactionAsync();
        var value = await allocator.AllocateAsync(_tenantId, FinancialDocumentType.Invoice, _series, CancellationToken.None);
        await transaction.RollbackAsync();
        return value;
    }
}
