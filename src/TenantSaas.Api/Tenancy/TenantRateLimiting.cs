using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TenantSaas.Api.Tenancy;

/// <summary>
/// Noisy-neighbour protection: one fixed-window bucket per resolved tenant, sized by plan.
/// Must run after <see cref="TenantResolutionMiddleware"/> so the partition key is the canonical
/// tenant id from the server-side registry, never a raw client value.
/// Stub: in-process counters only; a multi-instance deployment needs a distributed limiter or the gateway (APIM).
/// </summary>
public static class TenantRateLimiting
{
    public static IServiceCollection AddTenantRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (context.Items[TenantResolutionMiddleware.ItemKey] is not ITenantContext tenant)
                {
                    return RateLimitPartition.GetNoLimiter("untenanted");
                }

                var registry = context.RequestServices.GetRequiredService<ITenantRegistry>();
                return RateLimitPartition.GetFixedWindowLimiter(tenant.TenantId, id => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = registry.Get(id).Plan.RequestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
                    .WriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = context.HttpContext,
                        ProblemDetails =
                        {
                            Status = StatusCodes.Status429TooManyRequests,
                            Title = "Tenant request quota exceeded",
                            Detail = "This tenant's plan request limit for the current window is exhausted."
                        }
                    });
            };
        });
}
