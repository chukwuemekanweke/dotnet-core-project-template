using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// Keyset paging for document lists sorted by one key and then by id in the same direction. The continuation predicate is
/// built from the same key expression the list is ordered by, and follows PostgreSQL's default null placement
/// (<c>ASC NULLS LAST</c>, <c>DESC NULLS FIRST</c>), so a page never skips or repeats a document, including documents
/// whose key is null. Keys are nullable value types or strings; the id is the unique tie-breaker.
/// </summary>
internal static class FinancialDocumentKeyset
{
    /// <summary>
    /// Returns up to <paramref name="limit"/> ids after <paramref name="after"/>, in order, and the position of the last
    /// one when more documents follow (null otherwise). Reads <c>limit + 1</c> rows and no count.
    /// </summary>
    public static async Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> PageAsync<TDocument, TKey>(
        IQueryable<TDocument> query,
        Expression<Func<TDocument, TKey>> key,
        Func<FinancialDocumentListPosition, TKey> keyOf,
        Func<TKey, Guid, FinancialDocumentListPosition> positionOf,
        FinancialDocumentSortDirection direction,
        FinancialDocumentListPosition? after,
        int limit,
        CancellationToken cancellationToken)
        where TDocument : Entity
    {
        if (after is not null)
        {
            query = query.Where(After(key, keyOf(after), after.Id, direction));
        }

        var ordered = direction == FinancialDocumentSortDirection.Ascending
            ? query.OrderBy(key).ThenBy(document => document.Id)
            : query.OrderByDescending(key).ThenByDescending(document => document.Id);
        var rows = await ordered
            .Select(Row(key))
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > limit;
        if (hasMore)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return (rows.Select(row => row.Id).ToArray(), hasMore ? positionOf(rows[^1].Key, rows[^1].Id) : null);
    }

    private static Expression<Func<TDocument, KeysetRow<TKey>>> Row<TDocument, TKey>(Expression<Func<TDocument, TKey>> key)
        where TDocument : Entity
    {
        var document = key.Parameters[0];
        var constructor = typeof(KeysetRow<TKey>).GetConstructor([typeof(Guid), typeof(TKey)])!;
        return Expression.Lambda<Func<TDocument, KeysetRow<TKey>>>(
            Expression.New(constructor, Expression.Property(document, nameof(Entity.Id)), key.Body),
            document);
    }

    private static Expression<Func<TDocument, bool>> After<TDocument, TKey>(
        Expression<Func<TDocument, TKey>> key,
        TKey cursorKey,
        Guid cursorId,
        FinancialDocumentSortDirection direction)
        where TDocument : Entity
    {
        var document = key.Parameters[0];
        var ascending = direction == FinancialDocumentSortDirection.Ascending;
        var documentKey = key.Body;
        var documentId = Expression.Property(document, nameof(Entity.Id));
        // Closure members (not constants) so EF Core sends the cursor values as SQL parameters.
        var cursorKeyValue = Expression.Property(Expression.Constant(new KeysetValue<TKey>(cursorKey)), nameof(KeysetValue<TKey>.Value));
        var cursorIdValue = Expression.Property(Expression.Constant(new KeysetValue<Guid>(cursorId)), nameof(KeysetValue<Guid>.Value));
        var idBeyond = Beyond(documentId, cursorIdValue, ascending);
        var keyIsNull = Expression.Equal(documentKey, Expression.Constant(null, typeof(TKey)));

        Expression body;
        if (cursorKey is null)
        {
            // Ascending puts nulls last: only the remaining nulls follow. Descending puts them first: the remaining
            // nulls follow, then every non-null key.
            body = ascending
                ? Expression.AndAlso(keyIsNull, idBeyond)
                : Expression.OrElse(Expression.AndAlso(keyIsNull, idBeyond), Expression.Not(keyIsNull));
        }
        else
        {
            body = Expression.OrElse(
                Beyond(documentKey, cursorKeyValue, ascending),
                Expression.AndAlso(Expression.Equal(documentKey, cursorKeyValue), idBeyond));
            if (ascending)
            {
                body = Expression.OrElse(body, keyIsNull);
            }
        }

        return Expression.Lambda<Func<TDocument, bool>>(body, document);
    }

    /// <summary><paramref name="left"/> sorts after <paramref name="right"/> in the given direction.</summary>
    private static Expression Beyond(Expression left, Expression right, bool ascending)
    {
        if (left.Type == typeof(string) || left.Type == typeof(Guid))
        {
            var comparison = left.Type == typeof(string)
                ? Expression.Call(typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!, left, right)
                : Expression.Call(left, typeof(Guid).GetMethod(nameof(Guid.CompareTo), [typeof(Guid)])!, right);
            var zero = Expression.Constant(0);
            return ascending ? Expression.GreaterThan(comparison, zero) : Expression.LessThan(comparison, zero);
        }

        return ascending ? Expression.GreaterThan(left, right) : Expression.LessThan(left, right);
    }

    private sealed record KeysetRow<TKey>(Guid Id, TKey Key);

    private sealed class KeysetValue<T>(T value)
    {
        public T Value { get; } = value;
    }
}
