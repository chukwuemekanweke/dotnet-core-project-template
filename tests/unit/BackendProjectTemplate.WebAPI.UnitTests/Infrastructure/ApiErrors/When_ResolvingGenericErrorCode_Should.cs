using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_ResolvingGenericErrorCode_Should
{
    [Theory]
    [InlineData(400, "bad_request")]
    [InlineData(401, "authentication_required")]
    [InlineData(403, "forbidden")]
    [InlineData(404, "not_found")]
    [InlineData(405, "method_not_allowed")]
    [InlineData(406, "not_acceptable")]
    [InlineData(409, "conflict")]
    [InlineData(413, "payload_too_large")]
    [InlineData(415, "unsupported_media_type")]
    [InlineData(422, "unprocessable_entity")]
    [InlineData(429, "rate_limited")]
    [InlineData(418, "client_error")]
    [InlineData(500, "internal_error")]
    [InlineData(503, "service_unavailable")]
    [InlineData(502, "server_error")]
    public void MapTheStatusToAStableCode(int statusCode, string expectedCode)
    {
        ApiErrorCodes.ForStatus(statusCode).ShouldBe(expectedCode);
    }
}
