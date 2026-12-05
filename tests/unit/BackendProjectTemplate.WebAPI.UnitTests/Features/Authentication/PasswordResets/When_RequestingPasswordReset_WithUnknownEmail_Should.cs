using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.WebAPI.Features.Authentication.PasswordResets;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Authentication.PasswordResets;

public sealed class When_RequestingPasswordReset_WithUnknownEmail_Should
{
    [Fact]
    public async Task ReturnNotFound()
    {
        var context = new AuthenticationControllerTestContext();
        var validator = Substitute.For<IValidator<PasswordResetRequest>>();
        var completeValidator = Substitute.For<IValidator<CompletePasswordResetRequest>>();
        var request = new PasswordResetRequest("missing@example.com");

        validator.ValidateAsync(request, Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        context.IdentityService.FindByEmailAsync(request.Email).Returns((AppUser?)null);

        var sut = new PasswordResetsController(
            context.CreateRequestPasswordResetHandler(),
            context.CreateCompletePasswordResetHandler(),
            validator,
            completeValidator,
            context.CurrentActor).WithHttpContext();

        var result = await sut.Handle(request, CancellationToken.None);

        result.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "email_not_found");
    }
}
