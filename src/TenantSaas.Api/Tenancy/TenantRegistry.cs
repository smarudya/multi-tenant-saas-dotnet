namespace TenantSaas.Api.Tenancy;

public sealed record Plan(string Name, int MaxProjects, decimal MonthlyPriceUsd, int RequestsPerMinute);

public sealed record TenantInfo(string Id, string DisplayName, Plan Plan);

public interface ITenantRegistry
{
    bool Exists(string tenantId);
    string Canonical(string tenantId);
    TenantInfo Get(string tenantId);
}

/// <summary>Static, in-memory tenant directory. Stand-in for a control-plane database.</summary>
public sealed class InMemoryTenantRegistry : ITenantRegistry
{
    private readonly Dictionary<string, TenantInfo> _tenants =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["tenant-a"] = new("tenant-a", "Tenant A", new Plan("Free", 3, 0m, RequestsPerMinute: 60)),
            ["tenant-b"] = new("tenant-b", "Tenant B", new Plan("Pro", 50, 49m, RequestsPerMinute: 600)),
        };

    public bool Exists(string tenantId) => _tenants.ContainsKey(tenantId);
    public string Canonical(string tenantId) => _tenants[tenantId].Id;
    public TenantInfo Get(string tenantId) => _tenants[tenantId];
}
