using BackendProjectTemplate.Application.Common.Pagination;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Analytics;

public sealed class ActiveUserListValidator : AbstractValidator<ActiveUserListRequest>
{
    public ActiveUserListValidator(TimeProvider timeProvider)
    {
        RuleFor(request => request.Date).NotNull();
        RuleFor(request => request.Date)
            .Must(date => !date.HasValue || date.Value <= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime))
            .WithMessage("Date must not be in the future.");
        RuleFor(request => request.TenantId)
            .Must(AdministrativeAnalyticsValidation.IsNullOrNonEmpty)
            .WithMessage("TenantId must not be an empty GUID.");
        RuleFor(request => request.Limit).InclusiveBetween(1, CursorPagination.MaxLimit);
        RuleFor(request => request.Cursor).Must(CursorPagination.IsValid).WithMessage("Cursor is invalid.");
    }
}
