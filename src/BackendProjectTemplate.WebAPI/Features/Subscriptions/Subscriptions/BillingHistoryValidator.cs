using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Payments;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.Subscriptions;

public sealed class BillingHistoryValidator : AbstractValidator<BillingHistoryRequest>
{
    public BillingHistoryValidator()
    {
        RuleFor(request => request.BillingAccountOwnerType)
            .NotEmpty()
            .Must(value => Enum.TryParse<BillingAccountOwnerType>(value, true, out _))
            .WithMessage("BillingAccountOwnerType must be Tenant or Stakeholder.");
        RuleFor(request => request.Limit).InclusiveBetween(1, CursorPagination.MaxLimit);
        RuleFor(request => request.Cursor).Must(CursorPagination.IsValid).WithMessage("Cursor is invalid.");
    }
}
