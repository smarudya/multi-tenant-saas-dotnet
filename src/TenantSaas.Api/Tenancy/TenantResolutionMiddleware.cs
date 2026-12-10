using System.Text.RegularExpressions;

namespace TenantSaas.Api.Tenancy;

/// <summary>
/// Resolves the tenant from the X-Tenant-Id header. Requests under /api without a valid
/// header are rejected (fail closed). The tenant is stored in HttpContext.Items only;
/// handlers never accept a tenant id from route/query/body.
/// </summary>
public sealed partial class TenantResolutionMiddleware(RequestDelegate next)
{
    public const string ItemKey = "__tenant";

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$")]
    private static partial Regex ValidTenant();

    public async Task InvokeAsync(HttpContext context, ITenantRegistry registry)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var values = context.Request.Headers[TenantHeaders.TenantId];
        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
        {
            await Reject(context, StatusCodes.Status400BadRequest, "Exactly one X-Tenant-Id header is required.");
            return;
        }

        var id = values[0]!.Trim();
        if (!ValidTenant().IsMatch(id))
        {
            await Reject(context, StatusCodes.Status400BadRequest, "Malformed tenant id.");
            return;
        }

        if (!registry.Exists(id))
        {
            await Reject(context, StatusCodes.Status403Forbidden, "Unknown tenant.");
            return;
        }

        context.Items[ItemKey] = new TenantContext(registry.Canonical(id));
        await next(context);
    }

    private static async Task Reject(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = status, Title = "Tenant resolution failed", Detail = detail }
        });
    }
}

public static class TenantHttpContextExtensions
{
    public static ITenantContext GetTenant(this HttpContext context) =>
        context.Items[TenantResolutionMiddleware.ItemKey] as ITenantContext
        ?? throw new InvalidOperationException("Tenant not resolved; middleware misconfigured.");
}
