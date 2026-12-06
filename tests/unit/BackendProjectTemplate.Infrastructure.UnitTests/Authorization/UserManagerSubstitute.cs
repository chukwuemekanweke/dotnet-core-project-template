using BackendProjectTemplate.Domain.Authentication.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

internal static class UserManagerSubstitute
{
    public static UserManager<AppUser> Create() =>
        Substitute.For<UserManager<AppUser>>(
            Substitute.For<IUserStore<AppUser>>(),
            Options.Create(new IdentityOptions()),
            Substitute.For<IPasswordHasher<AppUser>>(),
            Array.Empty<IUserValidator<AppUser>>(),
            Array.Empty<IPasswordValidator<AppUser>>(),
            Substitute.For<ILookupNormalizer>(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<ILogger<UserManager<AppUser>>>());

    /// <summary>Returns a user manager that finds <paramref name="user"/> with the given current roles.</summary>
    public static UserManager<AppUser> WithRoles(AppUser user, params string[] roles)
    {
        var userManager = Create();
        userManager.FindByIdAsync(user.Id.ToString()).Returns(user);
        userManager.GetRolesAsync(user).Returns(roles);
        return userManager;
    }
}
