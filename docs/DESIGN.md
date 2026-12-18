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

## ADR-04: Evolving to Multi-Tenancy (Franchise-Isolated Storefronts)
If each IPL franchise later requires isolated data, custom catalogues, and franchise-specific admins:
1. **Tenant Resolution & Auth:** Include a `tenantId` (`franchiseId`) claim in the JWT and resolve `ITenantContext` in middleware on every request.
2. **Data Isolation Strategy:**
   - *Tier 1 (Logical Isolation — Lowest Cost):* Add `tenantId` to `Users`, `Roles`, `Carts`, and `Orders`, or use **Hierarchical Partition Keys** (`[/tenantId, /userId]`) in Cosmos DB so all queries are strictly scoped to `WHERE c.tenantId = @tenantId`. `Products` is already partitioned by `/franchise`.
   - *Tier 2 (Physical Isolation — Enterprise / Compliance):* Route high-volume franchises to dedicated Cosmos DB containers or databases via a `TenantConnectionResolver` keyed by `tenantId` without changing `Application` or `Domain` business logic.
3. **RBAC:** Scope `catalogue:write` and `roles:manage` permissions to the admin's `tenantId` claim so a Chennai Super Kings admin cannot modify Mumbai Indians inventory.
