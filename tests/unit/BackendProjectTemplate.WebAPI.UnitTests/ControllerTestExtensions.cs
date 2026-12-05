using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.UnitTests;

internal static class ControllerTestExtensions
{
    /// <summary>
    /// Gives a directly constructed controller the request it would have inside MVC, so explicit
    /// <c>ApiProblem</c> responses can read the request identifiers.
    /// </summary>
    public static TController WithHttpContext<TController>(this TController controller, HttpContext? httpContext = null)
        where TController : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext ?? new DefaultHttpContext() };
        return controller;
    }
}
