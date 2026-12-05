using Asp.Versioning;
using BackendProjectTemplate.Application.ReferenceData.Features.GetCurrencies;
using BackendProjectTemplate.Domain.Common.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.ReferenceData.Currencies;

/// <summary>
/// Currency directory: every currency the platform recognizes, active or deactivated, with its authoritative
/// minor-unit exponent. Recognition is not payment eligibility. Unlike the anonymous country list it requires a
/// signed-in user with an active session: its consumers are authenticated portal screens (for example the
/// admin reporting currency filter) and it includes deactivated platform configuration.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicyNames.RequireActiveSession)]
[Route(EndpointUrl.Currencies.Route)]
public sealed class CurrenciesController(GetCurrenciesHandler handler) : ControllerBase
{
    /// <summary>Lists recognized currencies ordered by ISO code; an empty catalog returns an empty array.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<GetCurrenciesResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<GetCurrenciesResponse>>> Handle(CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(cancellationToken));
}
