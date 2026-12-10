using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TenantSaas.Tests;

public class TenantRateLimitTests
{
    private const int FreePlanRequestsPerMinute = 60;

    [Fact]
    public async Task Free_tenant_is_throttled_without_affecting_other_tenant()
    {
        var factory = new WebApplicationFactory<Program>();
        var a = factory.CreateClient(); a.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var b = factory.CreateClient(); b.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-b");

        for (var i = 0; i < FreePlanRequestsPerMinute; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/projects")).StatusCode);
        }

        var throttled = await a.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.Equal("application/problem+json", throttled.Content.Headers.ContentType?.MediaType);
        Assert.True(throttled.Headers.Contains("Retry-After"));

        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync("/api/projects")).StatusCode);
    }

    [Fact]
    public async Task Header_casing_cannot_be_used_to_get_a_second_bucket()
    {
        var factory = new WebApplicationFactory<Program>();
        var lower = factory.CreateClient(); lower.DefaultRequestHeaders.Add("X-Tenant-Id", "tenant-a");
        var upper = factory.CreateClient(); upper.DefaultRequestHeaders.Add("X-Tenant-Id", "TENANT-A");

        for (var i = 0; i < FreePlanRequestsPerMinute; i++)
        {
            await lower.GetAsync("/api/projects");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await upper.GetAsync("/api/projects")).StatusCode);
    }

    [Fact]
    public async Task Health_is_not_tenant_rate_limited()
    {
        var client = new WebApplicationFactory<Program>().CreateClient();

        for (var i = 0; i <= FreePlanRequestsPerMinute; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        }
    }

    [Fact]
    public async Task Rejections_use_problem_details_and_carry_correlation_id()
    {
        var client = new WebApplicationFactory<Program>().CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/projects");
        request.Headers.Add("X-Correlation-ID", "tenant-corr-1");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("tenant-corr-1", response.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
