# System Design & Architecture Decision Records (ADRs)

## System Overview
The **IPL Franchise Merchandise Store** is built as a **Modular Monolith** using **.NET 10 (ASP.NET Core Web API)**, **Azure Cosmos DB**, and **Angular (TypeScript)**.

```text
[Angular Frontend] ──(HTTPS / REST + JWT + X-Request-Id / X-Correlation-Id)──> [.NET 10 Web API]
                                                                                       │
                               ┌───────────────────────────┬───────────────────────────┘
                               ▼                           ▼                           ▼
                         [Auth & RBAC]            [Catalogue & Audits]        [Cart & Checkout]
                               │                           │                           │
                               └───────────────────────────┴───────────────────────────┘
                                                           ▼
                                             [Azure Cosmos DB Emulator]
                        (Products, ProductAudits, Carts, Orders, IdempotencyRecords, Users, Roles)
```

---

## ADR-01: Modular Monolith vs. Microservices
- **Decision:** Build a single ASP.NET Core Web API organized by Clean Architecture layers (`Domain`, `Application`, `Infrastructure`, `Api`) rather than separate microservices.
- **Justification:** Checkout requires coordinating cart validation, multi-item optimistic stock deduction, order creation, and cart clearing. In-process execution enables clean compensating rollbacks on partial failure without distributed sagas, message brokers, or inter-service latency.
- **Patterns Rejected:** Microservices (over-engineered for scope; complicates atomic stock invariants) and full Event Sourcing (point-reads + an append-only `ProductAudits` container satisfy auditability with far less complexity).

## ADR-02: Cosmos DB Container & Partition Key Strategy

| Container | Partition Key | Access Pattern & RU Efficiency |
| :--- | :--- | :--- |
| `Products` | `/franchise` | Single-partition queries when filtering by franchise; parallel 1-RU point-reads (`ReadItemAsync`) during cart sync and checkout. Composite index on `(name ASC, id ASC)` supports deterministic `ContinuationToken` paging. |
| `ProductAudits` | `/productId` | Append-only audit log recording who changed price/stock, when (UTC), old/new values, and reason. |
| `Carts` | `/userId` | 1-RU point-read and upsert per user (`id = userId`), guaranteeing strong single-partition consistency. |
| `Orders` | `/userId` | Single-partition `ORDER BY createdAtUtc DESC` queries with `ContinuationToken` pagination and UTC date-range filtering. |
| `IdempotencyRecords` | `/partitionKey` | Partitioned by `cart:{userId}` with a 24-hour TTL (`86400s`) for automatic storage cleanup. |
| `Users` & `Roles` | `/email` & `/id` | 1-RU login lookups by normalized email and fast role/permission resolution. |

## ADR-03: Concurrency Control & Idempotency
- **Optimistic Concurrency (`_etag` / `If-Match`):** Every `Product` update (admin price/stock changes and checkout stock deductions) passes `ItemRequestOptions.IfMatchEtag`. Concurrent writes return HTTP `412 Precondition Failed` (`ConcurrencyConflictException`).
- **Concurrent Checkout Race Handling:** During checkout, each line item performs up to 3 ETag read-modify-write attempts. If stock reaches `0` (e.g., two buyers racing for the last signed photograph), the second checkout fails cleanly with HTTP `409 Conflict` (`ProblemDetails`), runs compensating restocks for any earlier lines in that checkout, and preserves the user's cart.
- **Idempotency:** Cart mutations require a client-generated `X-Request-Id` UUID; checkouts require a client-generated `OrderId` UUID. Retries return the exact original payload without double-mutating stock or creating duplicate orders.

## ADR-04: Evolving to Multi-Tenancy (Franchise-Isolated Storefronts — Design Only)

To support each IPL franchise running its own isolated store (managing its own catalogue, stock, and sales reports without cross-tenant data leakage), the system would evolve across five areas:

### 1. Data Model & Cosmos DB Partition Key Changes
* **Tenant Identifier (`tenantId`):** Introduce a mandatory `tenantId` (canonical franchise slug, e.g., `csk`, `mi`, `rcb`) on every tenant-scoped entity (`Product`, `ProductAuditEntry`, `Cart`, `Order`, `Role`, and `UserAccount`).
* **Partition Key Strategy (Hierarchical Partition Keys):**
  * `Products` & `ProductAudits`: Already partitioned by `/franchise` (or `/tenantId`), meaning catalogue queries and stock updates are naturally isolated per franchise.
  * `Carts` & `Orders`: Migrate from `/userId` to Cosmos DB **Hierarchical Partition Keys** (`[/tenantId, /userId]`). This isolates a user's CSK storefront cart/orders from their MI storefront cart/orders while preserving single-partition 1-RU point-reads.
  * `Users`: Keep global identity partitioned by `/email` so one fan account can shop across multiple franchise storefronts, while storing per-tenant role assignments (`TenantRoles: Dictionary<string, List<string>>`).

### 2. API Contract & Tenant Resolution Changes
* **Tenant Identification:** Resolve `tenantId` explicitly via subdomain (`csk.iplstore.in`), route prefix (`/api/v1/tenants/{tenantId}/products`), or a required `X-Tenant-Id` header—never trusted from client-supplied request body fields.
* **Request Pipeline (`ITenantContext`):** Add `TenantResolutionMiddleware` early in the ASP.NET Core pipeline to validate that `tenantId` exists, attach it to `ITenantContext` and structured `ILogger` scopes (`TenantId`), and enforce repository query filters automatically.
* **Sales Reports Endpoint:** Add `GET /api/v1/tenants/{tenantId}/reports/sales` querying `Orders` scoped strictly to `PartitionKey(tenantId)` (or materialized daily rollups via Cosmos DB Change Feed).

### 3. Authorization (Tenant-Scoped RBAC)
* **JWT Claims:** Embed `tenant_id` (for franchise staff/admins) alongside `permission` claims in the JWT.
* **Cross-Tenant Enforcement:** Add a custom `TenantAuthorizationHandler` that compares the route/header `tenantId` against the caller's `tenant_id` claim. A `Chennai Super Kings` admin attempting to update `Mumbai Indians` prices or view MI sales reports receives `403 Forbidden` (or `404 Not Found` to avoid leaking resource existence).
* **Platform Super-Admin:** Reserve a separate `platform:admin` permission for league-wide operations.

### 4. Migration Strategy for Existing Single-Store Data (Zero Downtime)
1. **Expand (Dual-Write / Backfill):** Add nullable `tenantId` to existing documents. Run an idempotent background migration worker (reading via Cosmos DB Change Feed or continuation-token batching) to backfill `tenantId = franchise` on all existing `Products`, `ProductAudits`, `Orders`, and `Carts`.
2. **Shadow-Read & Verify:** Update repositories to write `tenantId` on all new documents while falling back to legacy partition keys during reads until 100% of records are backfilled and verified via count/checksum reconciliation.
3. **Contract (Cutover):** Switch `Carts` and `Orders` to new containers partitioned by `[/tenantId, /userId]`, make `tenantId` mandatory on all queries, and retire legacy un-scoped endpoints.

### 5. What I Would Do First
**First, introduce `ITenantContext` + `TenantResolutionMiddleware` and enforce tenant-scoped authorization policies (`TenantAuthorizationHandler`) across the API and Repository interfaces before touching data migrations.** Establishing strict tenant isolation boundaries in code and automated cross-tenant security tests first guarantees no data leak can occur while backfilling and migrating existing Cosmos DB containers.

## API Versioning & Backwards-Compatibility Strategy
* **Versioning Scheme:** All endpoints are explicitly versioned via URL path prefix (`/api/v1/...`), isolating breaking contract changes (which would require `/api/v2`) from additive v1 enhancements.
* **Backwards-Compatible Contract Evolution:** In `/api/v1/products`, we added two optional, nullable response properties—`editionLabel` on `ProductDto` and `totalCount` on `PagedResult<T>`—without altering, renaming, or removing existing JSON keys or changing HTTP status codes.
* **How Existing Clients Are Protected:**
  1. **Tolerant Reader Principle:** Standard JSON deserializers (`System.Text.Json`, TypeScript/Angular interfaces, mobile clients) ignore unknown additive fields by default, so older v1 clients continue parsing `id`, `name`, `priceInr`, and `items` without errors.
  2. **Non-Breaking Request Contracts:** All request DTOs retain their original required properties; any new optional parameters default cleanly on the server.
  3. **When `/api/v2` Would Be Introduced:** Breaking changes—such as removing a field, changing a data type (e.g., `priceInr` from number to object), or altering error response shapes—would be released under `/api/v2` while keeping `/api/v1` active during a deprecation window.
