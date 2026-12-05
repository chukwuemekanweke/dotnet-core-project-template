using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;

public sealed class ListAdminTenantsValidator : AbstractValidator<ListAdminTenantsRequest>
{
    public const int MaxLimit = 100;
    public const int MaxSearchLength = 200;

    public ListAdminTenantsValidator()
    {
        RuleFor(request => request.Limit).InclusiveBetween(1, MaxLimit);
        RuleFor(request => request.Search)
            .MaximumLength(MaxSearchLength)
            .When(request => request.Search is not null);
        RuleFor(request => request.Cursor)
            .Must(cursor => TenantDirectoryCursor.TryDecode(cursor, out _))
            .When(request => !string.IsNullOrWhiteSpace(request.Cursor))
            .WithMessage("Cursor is invalid.");
    }
}
