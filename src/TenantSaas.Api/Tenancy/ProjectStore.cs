using System.Collections.Concurrent;

namespace TenantSaas.Api.Tenancy;

public sealed record Project(Guid Id, string Name);

/// <summary>
/// In-memory store partitioned by tenant. Every operation requires the tenant id as its first
/// argument, so there is no API surface that can enumerate across tenants.
/// </summary>
public interface IProjectStore
{
    Project? Add(string tenantId, string name, int limit);
    IReadOnlyList<Project> List(string tenantId);
    Project? Get(string tenantId, Guid id);
    bool Delete(string tenantId, Guid id);
}

public sealed class InMemoryProjectStore : IProjectStore
{
    private readonly ConcurrentDictionary<string, TenantPartition> _partitions =
        new(StringComparer.OrdinalIgnoreCase);

    private sealed class TenantPartition
    {
        public readonly object Gate = new();
        public readonly Dictionary<Guid, Project> Items = new();
    }

    private TenantPartition Part(string tenantId) => _partitions.GetOrAdd(tenantId, _ => new TenantPartition());

    public Project? Add(string tenantId, string name, int limit)
    {
        var p = Part(tenantId);
        lock (p.Gate)
        {
            if (p.Items.Count >= limit) return null;
            var project = new Project(Guid.NewGuid(), name);
            p.Items[project.Id] = project;
            return project;
        }
    }

    public IReadOnlyList<Project> List(string tenantId)
    {
        var p = Part(tenantId);
        lock (p.Gate) return p.Items.Values.ToList();
    }

    public Project? Get(string tenantId, Guid id)
    {
        var p = Part(tenantId);
        lock (p.Gate) return p.Items.GetValueOrDefault(id);
    }

    public bool Delete(string tenantId, Guid id)
    {
        var p = Part(tenantId);
        lock (p.Gate) return p.Items.Remove(id);
    }
}
