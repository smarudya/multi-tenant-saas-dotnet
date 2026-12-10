# Tenant Isolation — Threat Notes

Scope: this lab's pooled (shared-process, shared-store) isolation model. Not a production security review.

## Model

- Tenant identity comes from the `X-Tenant-Id` header, resolved once by `TenantResolutionMiddleware`.
- Resolved tenant is stored in `HttpContext.Items`; handlers read it via `GetTenant()`.
- `IProjectStore` takes `tenantId` as its first argument on every method. No cross-tenant enumeration API exists.
- Unknown / malformed / duplicated headers fail closed (400/403) before any handler runs.
- Cross-tenant ID lookups return `404`, not `403`, to avoid confirming existence.

## Threats

| # | Threat | Mitigation in lab | Test | Residual risk |
|---|--------|-------------------|------|---------------|
| T1 | Missing tenant header | 400 under `/api` | `Missing_header_is_rejected` | None |
| T2 | Unknown tenant | 403 via registry check | `Invalid_or_unknown_tenant_is_rejected` | Tenant enumeration via 403 vs 400 |
| T3 | Header injection / traversal (`../x`, comma lists) | Strict regex, exactly one header value | `Invalid_or_unknown_tenant_is_rejected`, `Duplicate_header_is_rejected` | Proxy header-smuggling not modeled |
| T4 | Cross-tenant list | Partitioned store | `Tenant_cannot_list_other_tenants_data` | — |
| T5 | IDOR by guessing/obtaining a GUID | Lookup scoped by tenant | `Tenant_cannot_read_or_delete_other_tenants_item_by_id` | — |
| T6 | Tenant override via query/body | Only header is trusted | `Body_or_query_tenant_override_is_ignored` | — |
| T7 | Case-variant ids creating split/duplicate partitions | Canonicalized via registry; case-insensitive store | `Tenant_header_is_case_insensitive_...` | — |
| T8 | Noisy neighbor / plan abuse | Per-tenant project cap; per-tenant fixed-window request limit sized by plan (Free 60/min, Pro 600/min), keyed on the canonical tenant id → `429` + `Retry-After` | `Plan_limit_is_enforced_...`, `TenantRateLimitTests` | In-process counters (single instance); no CPU/memory quotas; without authentication a caller can spend another tenant's budget by claiming its id |

## Explicit non-goals / known gaps

- **No authentication.** `X-Tenant-Id` is a client-supplied claim. In production the tenant must be derived from a validated token (e.g. JWT `tid` claim) and any header cross-checked against it. As built, any caller can claim any tenant. This is the largest gap.
- No authorization (roles/permissions) inside a tenant.
- In-memory storage: no persistence, single instance only. A real system needs row-level security / schema- or database-per-tenant, with tenant filter enforced below application code (e.g. EF global query filters + Postgres RLS).
- No tenant-scoped caching, logging, or background-job isolation.
- No audit logging, encryption-at-rest per tenant, or data residency.
- Subscription endpoint is a stub: no billing provider, webhooks, or entitlement sync.
- Timing/side channels, DoS, and resource isolation not analysed.

## Production hardening checklist

1. Authenticate; derive tenant from token; reject header/token mismatch.
2. Enforce isolation at the data layer (RLS or separate schemas/DBs), not only in app code.
3. Tenant-aware rate limiting and quotas: move the in-process stub to a distributed limiter (Redis) or the gateway (APIM `rate-limit-by-key` on the token's `tid`).
4. Include tenant id in every log/trace (correlation id is already in the log scope); never share cache keys across tenants.
5. Automated cross-tenant tests for every new endpoint (extend `TenantIsolationTests`).
