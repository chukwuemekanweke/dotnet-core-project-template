using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

/// <summary>
/// Attempts the writes an application bug, a detached update or a hand-written query could make. EF paths
/// must fail with <see cref="FinancialDocumentImmutabilityException"/>; paths that skip EF must be refused by
/// the database itself. Privileged maintenance (superuser, replica role, disabled triggers) is out of scope.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_BypassingFinancialDocumentImmutability_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task RefuseSetBasedAndRawSqlChangesToIssuedDocuments()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);
        var receiptId = (await IssueReceiptAsync(paymentId)).ShouldNotBeNull().ReceiptId;

        await RefusedByDatabaseAsync(db => db.Invoices.Where(item => item.Id == invoiceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.GrandTotal, 1m)));
        await RefusedByDatabaseAsync(db => db.Invoices.Where(item => item.Id == invoiceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IsDeleted, true)));
        await RefusedByDatabaseAsync(db => db.Invoices.Where(item => item.Id == invoiceId).ExecuteDeleteAsync());
        await RefusedByDatabaseAsync(db => db.InvoiceLines.Where(item => item.InvoiceId == invoiceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Description, "Changed")));
        await RefusedByDatabaseAsync(db => db.InvoiceLines.Where(item => item.InvoiceId == invoiceId).ExecuteDeleteAsync());
        await RefusedByDatabaseAsync(db => db.Receipts.Where(item => item.Id == receiptId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.AmountReceived, 1m)));
        await RefusedByDatabaseAsync(db => db.Receipts.Where(item => item.Id == receiptId).ExecuteDeleteAsync());
        await RefusedByDatabaseAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE financial_documents."Invoices" SET "IssuerName" = 'Forged' WHERE "Id" = {invoiceId}"""));
        await RefusedByDatabaseAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE financial_documents."Invoices" SET "Status" = 1, "PublicNumber" = NULL WHERE "Id" = {invoiceId}"""));
        await RefusedByDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""TRUNCATE financial_documents."Receipts" """));
        await RefusedByDatabaseAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                CREATE TEMP TABLE line_copy ON COMMIT DROP AS
                SELECT * FROM financial_documents."InvoiceLines" WHERE "InvoiceId" = {invoiceId}
                """);
            await db.Database.ExecuteSqlRawAsync("""UPDATE line_copy SET "Id" = gen_random_uuid(), "Sequence" = "Sequence" + 1""");
            return await db.Database.ExecuteSqlRawAsync("""INSERT INTO financial_documents."InvoiceLines" SELECT * FROM line_copy""");
        });

        var stored = await QueryAsync(db => db.Invoices.AsNoTracking().IgnoreQueryFilters().Include(item => item.Lines)
            .SingleAsync(item => item.Id == invoiceId));
        stored.Status.ShouldBe(InvoiceStatus.Paid);
        stored.Issuer!.Name.ShouldBe("Issuer");
        stored.Lines.ShouldHaveSingleItem().Description.ShouldBe("Subscription");
        (await CountReceiptsAsync(paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task RefuseInsertingDocumentsThatSkipTheirLifecycle()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);

        await RefusedByDatabaseAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                CREATE TEMP TABLE issued_copy ON COMMIT DROP AS
                SELECT * FROM financial_documents."Invoices" WHERE "Id" = {invoiceId}
                """);
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE issued_copy SET "Id" = gen_random_uuid(),
                    "NumberSequence" = "NumberSequence" + 1000, "PublicNumber" = "PublicNumber" || '-X'
                """);
            return await db.Database.ExecuteSqlRawAsync("""INSERT INTO financial_documents."Invoices" SELECT * FROM issued_copy""");
        });
    }

    [Fact]
    public async Task RejectDetachedUpdatesThatForgeAnIssuedInvoice()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);
        var rowVersion = await QueryAsync(db => db.Invoices.AsNoTracking()
            .Where(item => item.Id == invoiceId).Select(item => item.RowVersion).SingleAsync());

        await ExecuteAsync(async db =>
        {
            var account = await db.BillingAccounts.AsNoTracking().SingleAsync(item => item.Id == StakeholderAccountId);
            var currency = await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == NairaId);
            var forged = Invoice.CreateDraft(
                InvoiceSourceAttribution.ForExternalBusinessOperation(account, "forged"),
                FinancialDocumentCurrency.FromReferenceData(currency));
            var entry = db.Entry(forged);
            entry.Property(item => item.Id).CurrentValue = invoiceId;
            entry.State = EntityState.Modified;
            entry.Property(item => item.RowVersion).OriginalValue = rowVersion;
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => db.SaveChangesAsync());
        });

        var stored = await QueryAsync(db => db.Invoices.AsNoTracking().SingleAsync(item => item.Id == invoiceId));
        stored.Status.ShouldBe(InvoiceStatus.Issued);
        stored.PublicNumber.ShouldNotBeNull();
    }

    [Fact]
    public async Task KeepIssuedTotalsConsistentWhenADraftIsEditedConcurrently()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        var sequenceBefore = await LastAllocatedAsync(FinancialDocumentType.Invoice);

        using var editorScope = CreateScope();
        var editor = editorScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using (var transaction = await editor.Database.BeginTransactionAsync())
        {
            var draft = await editor.Invoices.Include(item => item.Lines).SingleAsync(item => item.Id == invoiceId);
            draft.RemoveLine(draft.Lines.Single().Id);
            await editor.SaveChangesAsync();
            draft.AddLine("First half", 1, PlanPriceMajorUnits / 2, 0, TaxSnapshot.NoTax());
            draft.AddLine("Second half", 1, PlanPriceMajorUnits / 2, 0, TaxSnapshot.NoTax());
            await editor.SaveChangesAsync();

            var issuance = IssueInvoiceAsync(invoiceId);
            await Task.Delay(TimeSpan.FromMilliseconds(750));
            issuance.IsCompleted.ShouldBeFalse("issuance should wait for the open draft edit");
            await transaction.CommitAsync();

            var exception = await Should.ThrowAsync<Exception>(() => issuance);
            (exception is FinancialDocumentConcurrencyException or FinancialDocumentImmutabilityException)
                .ShouldBeTrue(exception.ToString());
        }

        var stored = await QueryAsync(db => db.Invoices.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.Id == invoiceId));
        stored.Status.ShouldBe(InvoiceStatus.Draft);
        stored.Lines.Count.ShouldBe(2);
        stored.GrandTotal.ShouldBe(PlanPriceMajorUnits);
        stored.GrandTotal.ShouldBe(stored.Lines.Sum(line => line.Total));
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(sequenceBefore);

        var reissued = await IssueInvoiceAsync(invoiceId);
        reissued.PublicNumber.ShouldNotBeNull();
        (await QueryAsync(db => db.Invoices.AsNoTracking().SingleAsync(item => item.Id == invoiceId))).GrandTotal.ShouldBe(PlanPriceMajorUnits);
    }

    private Task RefusedByDatabaseAsync(Func<AppDbContext, Task<int>> write) =>
        ExecuteAsync(async db =>
        {
            var exception = await Should.ThrowAsync<PostgresException>(() => write(db));
            exception.SqlState.ShouldBe(PostgresErrorCodes.IntegrityConstraintViolation);
            exception.ConstraintName.ShouldNotBeNull().ShouldStartWith("TR_FinancialDocuments_");
        });
}
