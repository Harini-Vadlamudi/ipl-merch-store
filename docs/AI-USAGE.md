# AI Tool Usage & Engineering Verification Log

## How AI Was Used
AI assistance was used to accelerate scaffolding and boilerplate generation while keeping architectural decisions and edge-case verification under developer control:
* **Initial Scaffolding:** Generated Clean Architecture project structure (`Domain`, `Application`, `Infrastructure`, `Api`), DTO records, and RFC 7807 `ProblemDetails` exception mapping.
* **Frontend Boilerplate:** Scaffolded Angular standalone components using Signals (`signal()`, `computed()`), `HttpInterceptorFn` for JWT/Correlation-ID injection, and accessible form bindings.
* **Test & Documentation Drafting:** Assisted in drafting xUnit boundary/concurrency test scenarios, Vitest component specs, and initial markdown templates for ADRs.

## Manual Verification, Debugging & Adjustments
Every generated component was compiled, executed locally against the Windows Azure Cosmos DB Emulator and Docker, and refined based on real runtime behavior:
1. **Cosmos DB Docker-to-Windows Networking:** Adjusted the Cosmos DB connection configuration to separate `Host` (`host.docker.internal`) and `Port` (`8081`) via `UriBuilder`, and configured the Windows emulator with `/AllowNetworkAccess /NoFirewall /Key=...` so the containerized `.NET 10` API could connect reliably.
2. **Cart Load Latency Optimization:** Identified that cross-partition `ARRAY_CONTAINS` queries slowed down `GET /api/v1/cart` and replaced them with parallel single-partition point-reads (`Task.WhenAll` over `ReadItemAsync` using `(ProductId, Franchise)` keys).
3. **JSON Enum Deserialization & Franchise Normalization:** Added `JsonStringEnumConverter` in `Program.cs` so Angular string enum payloads (`"Jersey"`, `"Flag"`) bind cleanly, and added canonical franchise normalization in `Product` to prevent casing differences from splitting Cosmos DB partitions.
4. **Windows Application Control (WDAC) & Test Runner Adjustments:** Executed `dotnet test` inside the official `.NET 10` SDK Docker container to bypass local Windows WDAC DLL restrictions, and updated Angular unit tests to match Angular's zoneless configuration and Vitest assertion APIs (`.toBe(true)`).
5. **Concurrency & Rollback Verification:** Verified through multi-threaded xUnit tests (`Task.WhenAll` with `TaskCompletionSource` barrier) that concurrent checkouts for the last limited-edition item (`stock = 1`) never oversell and that partial checkout failures roll back deducted stock cleanly.
