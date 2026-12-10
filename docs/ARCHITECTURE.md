# Architecture — multi-tenant-saas-dotnet

> Portfolio lab for senior cloud / platform roles. Shared-app, shared-store ("pool") tenancy model in one process.

## 1. Context

```mermaid
flowchart LR
    TA([Tenant A users]) -->|X-Tenant-Id: tenant-a| API
    TB([Tenant B users]) -->|X-Tenant-Id: tenant-b| API
    API[TenantSaas.Api] --> Reg[(Tenant registry<br/>control plane stub)]
    API --> Store[(Project store<br/>partitioned by tenant)]
```

## 2. Request pipeline (order matters)

```mermaid
flowchart LR
    C[Correlation id] --> S[Security headers] --> E[Exception handler] --> T[TenantResolutionMiddleware<br/>fail closed] --> R[Rate limiter<br/>bucket per canonical tenant] --> EP[Endpoints<br/>tenant from HttpContext only]
```

- **Tenant resolution** happens once, server-side, and is canonicalised through the registry before anything else uses it.
- **Rate limiting** runs *after* resolution, so `TENANT-A` and `tenant-a` share one bucket and unknown tenants are rejected before they can create buckets.
- **Endpoints** never read a tenant id from route, query or body.

## 3. Trust boundaries

| Boundary | Control | Gap (documented) |
|---|---|---|
| Client → API | strict header validation, unknown tenant `403`, cross-tenant id `404` | header is unauthenticated; production derives tenant from token `tid` |
| Tenant ↔ tenant (data) | store API requires tenant id on every call | app-level only; production adds RLS / schema-per-tenant |
| Tenant ↔ tenant (capacity) | project cap per plan + request limit per plan | in-process, single instance |

Threat table and hardening checklist: [`TENANT_ISOLATION.md`](TENANT_ISOLATION.md).

## 4. Lab vs production

| Area | Lab | Production |
|---|---|---|
| Identity | `X-Tenant-Id` header | Entra ID token, tenant = `tid`, header cross-checked (see `entra-oidc-secure-api`) |
| Data | in-memory dictionary | Azure SQL / Postgres with RLS, or DB-per-tenant for premium tiers |
| Throttling | `PartitionedRateLimiter` per tenant | APIM `rate-limit-by-key` / Redis-backed limiter |
| Residency | none | region pinning per tenant (see `gdpr-data-residency-lab`) |
