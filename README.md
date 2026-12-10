# multi-tenant-saas-dotnet

A small .NET 8 lab demonstrating **tenant isolation fundamentals** for multi-tenant SaaS: header-based tenant resolution, tenant-partitioned storage, per-plan limits, and tests that prove Tenant A cannot see Tenant B's data.

> **Honest scope:** this is a lab, not a production system. There is **no authentication**, no persistence, and the subscription endpoint is a **stub**. See [docs/TENANT_ISOLATION.md](docs/TENANT_ISOLATION.md) for threat notes and known gaps.

## What it shows

- `TenantResolutionMiddleware` resolves `X-Tenant-Id`, validates it (single value, strict pattern, known tenant), and fails closed.
- `IProjectStore` is partitioned by tenant; every call requires a tenant id, so no API can enumerate across tenants.
- Cross-tenant ID access returns `404` (no existence leak). Query/body tenant overrides are ignored.
- Per-plan quota (`Free`: 3 projects, `Pro`: 50) enforced per tenant (`402` on overflow).
- **Per-tenant rate limit stub** (`Free`: 60 req/min, `Pro`: 600 req/min) keyed on the canonical tenant id, so one tenant's burst cannot starve another (`429` + `Retry-After`).
- RFC 7807 problem details for every rejection, `X-Correlation-ID` propagation, baseline security headers.

Architecture (pipeline order, trust boundaries, lab vs production): [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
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

16 integration tests (`WebApplicationFactory`): the original 12 isolation tests cover header validation, list/read/delete isolation, override attempts, case canonicalization, subscription, and quota independence; 4 more cover per-tenant throttling independence, case-variant bucket sharing, unthrottled health, and problem-details rejections.

## Not implemented

Authentication/authorization, persistent storage / RLS, billing provider, distributed rate limiting (the limiter is in-process), audit logging. Presented as a foundation for discussing multi-tenant design, not as a finished product.

## CI

GitHub Actions: restore, build, test on .NET 8 (`.github/workflows/ci.yml`).

## Portfolio map

This repo is one of ten **portfolio labs for senior cloud / platform roles** (.NET 8, Azure, platform engineering).
Each lab is deliberately scoped and lists its limits; none claims to be a production system.

| Pack | Repo | Focus |
|---|---|---|
| Cloud engineering | [azure-orders-microservice](https://github.com/smarudya/azure-orders-microservice) | Orders API, transactional outbox, Service Bus, problem details |
| Cloud engineering | [dotnet-aci-k8s-lab](https://github.com/smarudya/dotnet-aci-k8s-lab) | Hardened container, Kubernetes probes, HPA, PDB, network policy |
| Cloud engineering | [iac-azure-bicep-terraform](https://github.com/smarudya/iac-azure-bicep-terraform) | Bicep + Terraform, naming and cost-tag conventions, mock-provider tests |
| Cloud engineering | [cloud-observability-demo](https://github.com/smarudya/cloud-observability-demo) | OpenTelemetry, KQL, SLIs/SLOs, burn-rate alerts, incident runbook |
| Cloud engineering | [ai-assist-api-azure](https://github.com/smarudya/ai-assist-api-azure) | Azure OpenAI assist API, per-client rate limits, request size limits |
| Institutional | [entra-oidc-secure-api](https://github.com/smarudya/entra-oidc-secure-api) | Entra ID / OIDC resource server, exact-scope policies, JWKS |
| Institutional | [multi-tenant-saas-dotnet](https://github.com/smarudya/multi-tenant-saas-dotnet) | Tenant isolation, per-tenant quotas and rate limits |
| Institutional | [event-payments-saga](https://github.com/smarudya/event-payments-saga) | Idempotent payments, saga + compensation, outbox, audit |
| Institutional | [gdpr-data-residency-lab](https://github.com/smarudya/gdpr-data-residency-lab) | Fail-closed data residency, PII log redaction |
| Institutional | [platform-golden-path](https://github.com/smarudya/platform-golden-path) | Service template, shared HTTP baseline (ADR-0002), CODEOWNERS |

Every ASP.NET Core API in the portfolio follows the same HTTP baseline: `X-Correlation-ID`, security headers,
RFC 7807 problem details and `/health` + `/ready` probes
([ADR-0002](https://github.com/smarudya/platform-golden-path/blob/main/docs/adr/0002-service-baseline.md)).
