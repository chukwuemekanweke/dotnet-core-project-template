using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Stakeholders.AdminTenants;

/// <summary>
/// Exercises the tenant directory against PostgreSQL as an administrator whose own tenant differs from the
/// listed tenants. Every seeded name starts with a per-test token so searches are isolated from tenants other
/// tests leave in the shared database.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_ListingAdminTenants_WithAllocatePermission_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    // Letters only, so collation rules for digits and punctuation never affect the shared prefix.
    private readonly string _token = string.Concat(Guid.CreateVersion7().ToString("N")[^10..].Select(character => (char)('A' + Convert.ToInt32(character.ToString(), 16))));
    private readonly Dictionary<Guid, string> _seeded = [];
    private Guid _deletedTenantId;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        foreach (var suffix in new[] { "Bravo", "Alpha", "Bravo", "Charlie", "100% Gamma_Co", "GammaXCo" })
        {
            var name = $"{_token} {suffix}";
            _seeded.Add(await AddTenantAsync(name), name);
        }

        _deletedTenantId = await AddTenantAsync($"{_token} Deleted", deleted: true);
        await GrantRoleAsync(ApplicationRoles.Administrator);
        await AuthenticateAsync();
    }

    [Fact]
    public async Task SearchCaseInsensitivelyAndPageByNameThenIdWithoutGapsOrRepeats()
    {
        // Digits sort before letters; duplicate names fall back to the PostgreSQL uuid order (its text order).
        var expected = _seeded
            .OrderBy(tenant => tenant.Value, StringComparer.Ordinal)
            .ThenBy(tenant => tenant.Key.ToString(), StringComparer.Ordinal)
            .Select(tenant => new AdminTenantResponse(tenant.Key, tenant.Value))
            .ToList();

        var singlePage = await ListAsync($"  {_token.ToLowerInvariant()}  ", null, 100);
        singlePage.Items.ShouldBe(expected);
        singlePage.NextCursor.ShouldBeNull();

        var paged = new List<AdminTenantResponse>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await ListAsync(_token, cursor, 4);
            page.Items.Count.ShouldBeLessThanOrEqualTo(4);
            paged.AddRange(page.Items);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);

        pages.ShouldBe(2);
        paged.ShouldBe(expected);

        var bravo = await ListAsync($"{_token} bRaVo", null, 1);
        bravo.Items.ShouldHaveSingleItem().Name.ShouldBe($"{_token} Bravo");
        bravo.NextCursor.ShouldNotBeNull();
        var secondBravo = await ListAsync($"{_token} bRaVo", bravo.NextCursor, 1);
        secondBravo.Items.ShouldHaveSingleItem().Name.ShouldBe($"{_token} Bravo");
        secondBravo.Items[0].Id.ShouldNotBe(bravo.Items[0].Id);
        secondBravo.NextCursor.ShouldBeNull();

        (await ListAsync("arli", null, 100)).Items.ShouldContain(new AdminTenantResponse(expected[4].Id, $"{_token} Charlie"));
        // An unescaped "_" would also match "GammaXCo".
        (await ListAsync("Gamma_Co", null, 100)).Items
            .Select(item => item.Name)
            .Where(name => name.StartsWith(_token, StringComparison.Ordinal))
            .ShouldBe([$"{_token} 100% Gamma_Co"]);
        (await ListAsync($"{_token} 100%", null, 100)).Items.Select(item => item.Name).ShouldBe([$"{_token} 100% Gamma_Co"]);
        (await ListAsync($"{_token} Deleted", null, 100)).Items.ShouldBeEmpty();
        var noMatch = await ListAsync($"{_token} Zulu", null, 100);
        noMatch.Items.ShouldBeEmpty();
        noMatch.NextCursor.ShouldBeNull();
    }

    [Fact]
    public async Task ListEveryEligibleTenantIncludingTenantsOutsideTheAdministratorsOwnWhenSearchIsBlank()
    {
        foreach (var search in new[] { string.Empty, "   " })
        {
            var ids = new List<Guid>();
            string? cursor = null;
            do
            {
                var page = await ListAsync(search, cursor, 100);
                ids.AddRange(page.Items.Select(item => item.Id));
                cursor = page.NextCursor;
            }
            while (cursor is not null && ids.Count < 100_000);

            ids.ShouldBeUnique();
            ids.ShouldContain(AdminTenantId);
            ids.ShouldContain(TargetTenantId);
            ids.ShouldContain(ForeignTenantId);
            _seeded.Keys.ShouldAllBe(id => ids.Contains(id));
            ids.ShouldNotContain(_deletedTenantId);
        }
    }

    [Fact]
    public async Task ReturnOnlyTenantIdAndName()
    {
        using var response = await Client.GetAsync($"{EndpointUrl.AdminTenants.V1}?search={Uri.EscapeDataString(_token)}&limit=1");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        document.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["items", "nextCursor"]);
        var item = document.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        item.EnumerateObject().Select(property => property.Name).ShouldBe(["id", "name"]);
    }

    [Fact]
    public async Task RejectInvalidPaginationAndSearchParameters()
    {
        string[] queries =
        [
            "cursor=not-a-cursor",
            "limit=0",
            $"limit={ListAdminTenantsValidator.MaxLimit + 1}",
            $"search={new string('a', ListAdminTenantsValidator.MaxSearchLength + 1)}"
        ];

        foreach (var query in queries)
        {
            using var response = await Client.GetAsync($"{EndpointUrl.AdminTenants.V1}?{query}");
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
            response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        }
    }

    private async Task<ListAdminTenantsResult> ListAsync(string search, string? cursor, int limit)
    {
        var url = $"{EndpointUrl.AdminTenants.V1}?search={Uri.EscapeDataString(search)}&limit={limit}";
        if (cursor is not null)
        {
            url += $"&cursor={Uri.EscapeDataString(cursor)}";
        }

        using var response = await Client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ListAdminTenantsResult>())!;
    }
}
