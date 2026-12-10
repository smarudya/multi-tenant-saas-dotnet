namespace TenantSaas.Api.Tenancy;

public interface ITenantContext
{
    string TenantId { get; }
}

public sealed record TenantContext(string TenantId) : ITenantContext;

public static class TenantHeaders
{
    public const string TenantId = "X-Tenant-Id";
}
