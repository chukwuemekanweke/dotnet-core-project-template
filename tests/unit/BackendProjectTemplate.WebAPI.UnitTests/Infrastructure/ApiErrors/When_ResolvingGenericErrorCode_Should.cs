using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_ResolvingGenericErrorCode_Should
{
    [Theory]
    [InlineData(400, false, "bad_request")]
    [InlineData(400, true, "validation_failed")]
    [InlineData(401, false, "authentication_required")]
    [InlineData(403, false, "forbidden")]
    [InlineData(404, false, "not_found")]
    [InlineData(409, false, "conflict")]
    [InlineData(410, false, "gone")]
    [InlineData(413, false, "payload_too_large")]
    [InlineData(415, false, "unsupported_media_type")]
    [InlineData(422, false, "unprocessable_entity")]
    [InlineData(422, true, "validation_failed")]
    [InlineData(423, false, "locked")]
    [InlineData(429, false, "rate_limited")]
    [InlineData(418, false, "client_error")]
    [InlineData(500, false, "internal_error")]
    [InlineData(503, false, "service_unavailable")]
    [InlineData(502, false, "server_error")]
    public void MapTheStatusToAStableCode(int statusCode, bool hasValidationErrors, string expectedCode)
    {
        ApiErrorCodes.ForStatus(statusCode, hasValidationErrors).ShouldBe(expectedCode);
    }
}
