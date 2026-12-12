using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments;

/// <summary>Validation rules shared by the invoice and receipt list requests.</summary>
public static class FinancialDocumentRequestRules
{
    public const int MaxNumberLength = 50;
    public const int MaxCustomerLength = 200;

    /// <summary>
    /// <c>Limit</c> is 1..<see cref="CursorPagination.MaxLimit"/>; <c>Cursor</c> must be blank or a cursor issued for the
    /// request's effective sort (<paramref name="isValidForSort"/>), so changing the sort mid-pagination is a 400.
    /// </summary>
    public static void Paging<T>(
        AbstractValidator<T> validator,
        Func<T, int> limit,
        Func<T, string?> cursor,
        Func<T, string?, bool> isValidForSort)
    {
        validator.RuleFor(request => limit(request))
            .InclusiveBetween(1, CursorPagination.MaxLimit)
            .OverridePropertyName("Limit");
        validator.RuleFor(request => cursor(request))
            .Must((request, value) => isValidForSort(request, value))
            .WithMessage("Cursor is invalid or was issued for a different sort.")
            .OverridePropertyName("Cursor");
    }

    public static void DateRange<T>(
        AbstractValidator<T> validator,
        Func<T, DateTimeOffset?> from,
        Func<T, DateTimeOffset?> to,
        string toPropertyName,
        string fromPropertyName)
    {
        validator.RuleFor(request => to(request))
            .Must((request, value) => value!.Value > from(request)!.Value)
            .When(request => from(request).HasValue && to(request).HasValue)
            .WithMessage($"{toPropertyName} must be later than {fromPropertyName}.")
            .OverridePropertyName(toPropertyName);
    }

    public static void OwnerType<T>(AbstractValidator<T> validator, Func<T, string?> ownerType)
    {
        validator.RuleFor(request => ownerType(request))
            .Must(StrictEnumParser.IsValidOrEmpty<BillingAccountOwnerType>)
            .WithMessage("BillingAccountOwnerType must be Tenant or Stakeholder.")
            .OverridePropertyName("BillingAccountOwnerType");
    }

    public static void ReceiptSourceRule<T>(AbstractValidator<T> validator, Func<T, string?> source)
    {
        validator.RuleFor(request => source(request))
            .Must(StrictEnumParser.IsValidOrEmpty<ReceiptSource>)
            .WithMessage("Source must be SubscriptionPurchase, SubscriptionRenewal or WalletTopUp.")
            .OverridePropertyName("Source");
    }

    public static void Search<T>(AbstractValidator<T> validator, Func<T, string?> number, Func<T, string?> customer)
    {
        validator.RuleFor(request => number(request))
            .MaximumLength(MaxNumberLength)
            .OverridePropertyName("Number");
        validator.RuleFor(request => customer(request))
            .MaximumLength(MaxCustomerLength)
            .OverridePropertyName("Customer");
    }

    public static void Currency<T>(AbstractValidator<T> validator, Func<T, string?> currencyCode)
    {
        validator.RuleFor(request => currencyCode(request))
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                (value.Trim().Length == 3 && value.Trim().All(char.IsAsciiLetter)))
            .WithMessage("CurrencyCode must be a three-letter ISO 4217 code.")
            .OverridePropertyName("CurrencyCode");
    }

    public static void Sort<T, TSortField>(
        AbstractValidator<T> validator,
        Func<T, string?> sortBy,
        Func<T, string?> sortDirection,
        string allowedSortFields)
        where TSortField : struct, Enum
    {
        validator.RuleFor(request => sortBy(request))
            .Must(StrictEnumParser.IsValidOrEmpty<TSortField>)
            .WithMessage($"SortBy must be one of {allowedSortFields}.")
            .OverridePropertyName("SortBy");
        validator.RuleFor(request => sortDirection(request))
            .Must(StrictEnumParser.IsValidOrEmpty<Domain.FinancialDocuments.ReadModels.FinancialDocumentSortDirection>)
            .WithMessage("SortDirection must be Ascending or Descending.")
            .OverridePropertyName("SortDirection");
    }
}
