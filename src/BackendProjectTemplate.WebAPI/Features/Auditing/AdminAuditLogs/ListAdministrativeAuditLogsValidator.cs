using BackendProjectTemplate.Application.Common.Pagination;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;

public sealed class ListAdministrativeAuditLogsValidator : AdministrativeAuditFilterValidator<ListAdministrativeAuditLogsRequest>
{
    public ListAdministrativeAuditLogsValidator()
    {
        RuleFor(request => request.Limit).InclusiveBetween(1, CursorPagination.MaxLimit);
        RuleFor(request => request.Cursor).Must(CursorPagination.IsValid).WithMessage("Cursor is invalid.");
    }
}
