using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.AdminUsers;

public sealed class ListAdminUsersValidator : AbstractValidator<ListAdminUsersRequest>
{
    public ListAdminUsersValidator()
    {
        RuleFor(request => request.Search).MaximumLength(200);
        RuleFor(request => request.Limit).InclusiveBetween(1, CursorPagination.MaxLimit);
        RuleFor(request => request.Cursor).Must(CursorPagination.IsValid).WithMessage("Cursor is invalid.");
        RuleFor(request => request.Role)
            .Must(role => role is null || ApplicationRoles.All.Contains(role, StringComparer.Ordinal))
            .WithMessage("Role must be one of the known application roles.");
    }
}

public sealed class AdminSecurityMutationValidator : AbstractValidator<AdminSecurityMutationRequest>
{
    public AdminSecurityMutationValidator()
    {
        RuleFor(request => request.Reason)
            .NotEmpty()
            .MaximumLength(AdministrativeSecurityAudit.MaxReasonLength);
    }
}
