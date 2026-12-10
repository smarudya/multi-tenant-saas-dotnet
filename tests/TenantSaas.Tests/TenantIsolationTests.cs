using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TenantSaas.Tests;

public class TenantIsolationTests
{
    private static HttpClient Client(string? tenant)
    {
        // Fresh factory per test => fresh in-memory state.
        var c = new WebApplicationFactory<Program>().CreateClient();
        if (tenant is not null) c.DefaultRequestHeaders.Add("X-Tenant-Id", tenant);
        return c;
    }

    private static async Task<Guid> Create(HttpClient c, string name)
    {
        var r = await c.PostAsJsonAsync("/api/projects", new { name });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Missing_header_is_rejected()
    {
        var r = await Client(null).GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData("unknown-tenant", HttpStatusCode.Forbidden)]
    [InlineData("../tenant-b", HttpStatusCode.BadRequest)]
    [InlineData("tenant-a,tenant-b", HttpStatusCode.BadRequest)]
    public async Task Invalid_or_unknown_tenant_is_rejected(string tenant, HttpStatusCode expected)
    {
        var r = await Client(tenant).GetAsync("/api/projects");
        Assert.Equal(expected, r.StatusCode);
    }

    [Fact]
    public async Task Duplicate_header_is_rejected()
    {
        var c = Client(null);
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/projects");
        req.Headers.Add("X-Tenant-Id", new[] { "tenant-a", "tenant-b" });
        Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Health_does_not_require_tenant()
    {
        Assert.Equal(HttpStatusCode.OK, (await Client(null).GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Tenant_cannot_list_other_tenants_data()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        await Create(a, "A-secret");
        await Create(b, "B-only");

        var listA = await a.GetStringAsync("/api/projects");
        var listB = await b.GetStringAsync("/api/projects");

        Assert.Contains("A-secret", listA);
        Assert.DoesNotContain("B-only", listA);
        Assert.Contains("B-only", listB);
        Assert.DoesNotContain("A-secret", listB);
    }

    [Fact]
    public async Task Tenant_cannot_read_or_delete_other_tenants_item_by_id()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        var id = await Create(a, "A-secret");

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/projects/{id}")).StatusCode);
    }

    [Fact]
    public async Task Body_or_query_tenant_override_is_ignored()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        await a.PostAsJsonAsync("/api/projects?tenantId=tenant-b", new { name = "sneaky", tenantId = "tenant-b" });

        Assert.DoesNotContain("sneaky", await b.GetStringAsync("/api/projects"));
        Assert.Contains("sneaky", await a.GetStringAsync("/api/projects"));
    }

    [Fact]
    public async Task Tenant_header_is_case_insensitive_but_maps_to_same_partition()
    {
        var factory = new WebApplicationFactory<Program>();
        var lower = factory.CreateClient(); lower.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var upper = factory.CreateClient(); upper.DefaultRequestHeaders.Add("X-Tenant-Id", "TENANT-A");

        await Create(lower, "shared-partition");
        Assert.Contains("shared-partition", await upper.GetStringAsync("/api/projects"));
    }

    [Fact]
    public async Task Subscription_reports_per_tenant_plan_and_usage()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        await Create(a, "one");

        var subA = await a.GetFromJsonAsync<JsonElement>("/api/subscription");
        var subB = await b.GetFromJsonAsync<JsonElement>("/api/subscription");

        Assert.Equal("Free", subA.GetProperty("plan").GetProperty("name").GetString());
        Assert.Equal(1, subA.GetProperty("usage").GetProperty("projects").GetInt32());
        Assert.Equal("Pro", subB.GetProperty("plan").GetProperty("name").GetString());
        Assert.Equal(0, subB.GetProperty("usage").GetProperty("projects").GetInt32());
    }

    [Fact]
    public async Task Plan_limit_is_enforced_per_tenant_without_affecting_others()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        for (var i = 0; i < 3; i++) await Create(a, $"p{i}");

        var over = await a.PostAsJsonAsync("/api/projects", new { name = "over" });
        Assert.Equal(HttpStatusCode.PaymentRequired, over.StatusCode);

        await Create(b, "b-still-fine");
    }
}
