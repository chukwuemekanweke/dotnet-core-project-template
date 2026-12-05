using BackendProjectTemplate.Domain.Authentication.Administration;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.AdminUsers;

internal static class AdminUserControllerSupport
{
    public static bool TryGetActorUserId(ClaimsPrincipal principal, out Guid actorUserId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), out actorUserId);

    public static ActorContext ActorContext(ICurrentActor currentActor) =>
        Domain.Common.Auditing.ActorContext.FromCurrentActor(currentActor);

    public static ActionResult<AdminUserMutationResponse> ToActionResult(
        ControllerBase controller,
        Guid userId,
        string action,
        AdminUserMutationResult result)
    {
        return result.Status switch
        {
            AdminUserMutationStatus.Succeeded => controller.Ok(
                new AdminUserMutationResponse(userId, action, true, result.Roles)),
            AdminUserMutationStatus.Unchanged => controller.Ok(
                new AdminUserMutationResponse(userId, action, false, result.Roles)),
            AdminUserMutationStatus.UserNotFound =>
                ApiProblem.NotFound(controller.HttpContext, AuthenticationErrorCodes.UserNotFound, result.Error),
            AdminUserMutationStatus.SessionNotFound =>
                ApiProblem.NotFound(controller.HttpContext, AuthenticationErrorCodes.SessionNotFound, result.Error),
            AdminUserMutationStatus.UnknownRole =>
                ApiProblem.BadRequest(controller.HttpContext, AdminUserErrorCodes.UnknownRole, result.Error),
            AdminUserMutationStatus.SelfProtection =>
                ApiProblem.Forbidden(controller.HttpContext, AdminUserErrorCodes.SelfProtection, result.Error),
            AdminUserMutationStatus.LastAdministrator =>
                ApiProblem.Conflict(controller.HttpContext, AdminUserErrorCodes.LastAdministrator, result.Error),
            AdminUserMutationStatus.IdentityFailure =>
                ApiProblem.Conflict(controller.HttpContext, AdminUserErrorCodes.IdentityOperationFailed, result.Error),
            _ => ApiProblem.InternalServerError(controller.HttpContext, ApiErrorCodes.InternalError)
        };
    }
}
