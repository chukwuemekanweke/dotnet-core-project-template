using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenClassifyingMailtrapFailures_Should
{
    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public void RetryTransientHttpFailures(HttpStatusCode statusCode)
    {
        MailtrapEmailTransportProvider.IsTransient(
                new HttpRequestException("Transient failure", null, statusCode))
            .ShouldBeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public void NotRetryPermanentHttpFailures(HttpStatusCode statusCode)
    {
        MailtrapEmailTransportProvider.IsTransient(
                new HttpRequestException("Permanent failure", null, statusCode))
            .ShouldBeFalse();
    }

    [Fact]
    public void RetryTimeoutsAndConnectionFailuresOnly()
    {
        MailtrapEmailTransportProvider.IsTransient(new TimeoutException()).ShouldBeTrue();
        MailtrapEmailTransportProvider.IsTransient(new HttpRequestException()).ShouldBeTrue();
        MailtrapEmailTransportProvider.IsTransient(new InvalidOperationException()).ShouldBeFalse();
        MailtrapEmailTransportProvider.IsTransient(new OperationCanceledException()).ShouldBeFalse();
    }
}
