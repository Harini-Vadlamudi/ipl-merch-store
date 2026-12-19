# Assumptions, Trade-Offs & Scope Extensions

## Core Business & Data Assumptions
* **Currency & Precision:** All product prices and order totals are stored and calculated in **Indian Rupees (INR)** using `decimal` values rounded to 2 decimal places (`₹1,999.00`).
* **Timestamps & Timezones:** All audit logs and order creation timestamps are persisted in **UTC** (`DateTimeOffset.UtcNow`) in Cosmos DB and converted to **IST (`Asia/Kolkata`)** in the Angular frontend by default.
* **Cart Quantity Limits:** Each cart line enforces a strict boundary of `1` to `10` units, further capped by the product's current `StockQuantity`.
* **Price & Stock Volatility:** Carts store a snapshot of unit prices at the time an item is added. If an admin changes a product's price or stock drops below the requested quantity before checkout, the API flags the cart and blocks checkout until the user explicitly reviews and accepts the updated cart. All product prices are tax-inclusive (INR MRP); shipping fees are intentionally excluded from v1 scope.
* **Order Immutability:** Completed orders store an immutable snapshot of product names, quantities, and unit prices at purchase time so subsequent admin price changes never alter historical receipts.

## Extra Scenarios Added Beyond the Minimum
1. **Self-Contained JWT Authentication (`Sign Up` & `Login`):** Issued and validated directly by the `.NET 10` API using HMAC-SHA256 tokens and PBKDF2 password hashing (`PasswordHasher<T>`), avoiding external SaaS dependencies so evaluators can run the entire stack offline.
2. **Dynamic Role & Permission Management (`/api/v1/roles`):** Admins can create custom roles, assign granular permissions (`catalogue:read`, `catalogue:write`, `cart:manage`, `orders:checkout`, `orders:read`, `roles:manage`), and assign roles to users via the Angular Admin UI.
3. **Admin Product Creation (`POST /api/v1/products`):** Admins can add new IPL merchandise items directly from the Catalogue UI with canonical franchise name normalization (preventing Cosmos DB partition fragmentation) and automatic `ProductAudits` logging.
4. **End-to-End Correlation ID Tracing (`X-Correlation-Id`):** Every Angular HTTP request attaches a UUID `X-Correlation-Id` header, which the backend echoes in response headers, injects into structured `ILogger` scopes, and includes in RFC 7807 `ProblemDetails` error responses.

## Known Trade-Offs & Limitations
* **Cross-Partition Catalogue Search:** Searching across all franchises without selecting a franchise filter executes a cross-partition Cosmos DB query. This is mitigated for small-to-medium catalogues using a composite index on `(name ASC, id ASC)`, capped page sizes (`1–50`), and `ContinuationToken` pagination.
* **Per-Item ETag Checkout vs. Transactional Batch:** Because `Products` is partitioned by `/franchise`, a multi-franchise cart spans multiple logical partitions and cannot use a single Cosmos DB `TransactionalBatch`. Instead, checkout uses per-item `_etag` optimistic concurrency retries paired with compensating restock rollbacks if a later line fails.
* **Local Development TLS Bypass:** In `Development` mode only, `CosmosClientOptions` bypasses certificate validation to support the local Azure Cosmos DB Emulator's self-signed certificate. Strict TLS validation remains enforced in non-development environments.
