# multi-tenant-saas-dotnet

A small .NET 8 lab demonstrating **tenant isolation fundamentals** for multi-tenant SaaS: header-based tenant resolution, tenant-partitioned storage, per-plan limits, and tests that prove Tenant A cannot see Tenant B's data.

> **Honest scope:** this is a lab, not a production system. There is **no authentication**, no persistence, and the subscription endpoint is a **stub**. See [docs/TENANT_ISOLATION.md](docs/TENANT_ISOLATION.md) for threat notes and known gaps.

## What it shows

- `TenantResolutionMiddleware` resolves `X-Tenant-Id`, validates it (single value, strict pattern, known tenant), and fails closed.
- `IProjectStore` is partitioned by tenant; every call requires a tenant id, so no API can enumerate across tenants.
- Cross-tenant ID access returns `404` (no existence leak). Query/body tenant overrides are ignored.
- Per-plan quota (`Free`: 3 projects, `Pro`: 50) enforced per tenant (`402` on overflow).
- Stub `GET /api/subscription` returning plan and usage from a static registry.

## Endpoints

| Method | Path | Notes |
|---|---|---|
| GET | `/health` | No tenant required |
| GET/POST | `/api/projects` | Tenant-scoped |
| GET/DELETE | `/api/projects/{id}` | Tenant-scoped |
| GET | `/api/subscription` | Stub; plan + usage |

Seeded tenants: `tenant-a` (Free), `tenant-b` (Pro).

```bash
dotnet run --project src/TenantSaas.Api
curl -H "X-Tenant-Id: tenant-a" -X POST localhost:5000/api/projects \
     -H "Content-Type: application/json" -d '{"name":"demo"}'
curl -H "X-Tenant-Id: tenant-b" localhost:5000/api/projects   # => []
```

## Test

```bash
dotnet test
```

12 integration tests (`WebApplicationFactory`) cover header validation, list/read/delete isolation, override attempts, case canonicalization, subscription, and quota independence.

## Not implemented

Authentication/authorization, persistent storage / RLS, billing provider, rate limiting, audit logging. Presented as a foundation for discussing multi-tenant design, not as a finished product.

## CI

GitHub Actions: restore, build, test on .NET 8 (`.github/workflows/ci.yml`).
