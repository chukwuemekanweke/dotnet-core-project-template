using BackendProjectTemplate.Application.Authentication.Features.SignIn;
using BackendProjectTemplate.Application.Stakeholders.Features.GetPreferences;
using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Stakeholders;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.Features.Authentication.Sessions;
using BackendProjectTemplate.WebAPI.Features.Stakeholders.Preferences;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Stakeholders.Preferences;

[Collection(nameof(ContainersCollection))]
public sealed class When_UpdatingBillingReminderPreference_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    private static readonly string PreferencesUrl = $"{EndpointUrl.Stakeholders.V1}/me/preferences";

    [Fact]
    public async Task DefaultToEnabledAndKeepTheSettingWhenTheFieldIsOmitted()
    {
        using var client = await SignInTargetAsync();

        (await GetPreferencesAsync(client)).BillingReminderEmails.ShouldBeTrue();

        using (var optOut = await client.PutAsJsonAsync(
            PreferencesUrl,
            new UpdatePreferencesRequest(StakeholderThemes.Default, SupportedLanguages.Default, false)))
        {
            optOut.StatusCode.ShouldBe(HttpStatusCode.NoContent, await optOut.Content.ReadAsStringAsync());
        }

        (await GetPreferencesAsync(client)).BillingReminderEmails.ShouldBeFalse();

        using (var themeOnly = await client.PutAsJsonAsync(
            PreferencesUrl,
            new { theme = StakeholderThemes.Default, language = SupportedLanguages.French }))
        {
            themeOnly.StatusCode.ShouldBe(HttpStatusCode.NoContent, await themeOnly.Content.ReadAsStringAsync());
        }

        var preferences = await GetPreferencesAsync(client);
        preferences.BillingReminderEmails.ShouldBeFalse();
        preferences.Language.ShouldBe(SupportedLanguages.French);

        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await dbContext.Stakeholders.SingleAsync(stakeholder => stakeholder.Id == TargetStakeholderId))
            .BillingReminderEmailsEnabled.ShouldBeFalse();
    }

    private async Task<HttpClient> SignInTargetAsync()
    {
        string email;
        using (var scope = CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            email = (await dbContext.Stakeholders
                .Where(stakeholder => stakeholder.Id == TargetStakeholderId)
                .Select(stakeholder => stakeholder.AppUser.Email)
                .SingleAsync())!;
        }

        var client = CreateRawClient();
        client.DefaultRequestHeaders.Add("X-Tenant-Id", TargetTenantId.ToString());
        using var signIn = await client.PostAsJsonAsync(EndpointUrl.Sessions.V1, new SignInRequest(email, Password));
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tokens = await signIn.Content.ReadFromJsonAsync<SignInResponse>();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        return client;
    }

    private static async Task<GetPreferencesResponse> GetPreferencesAsync(HttpClient client)
    {
        using var response = await client.GetAsync(PreferencesUrl);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<GetPreferencesResponse>())!;
    }
}
