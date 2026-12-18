# IPL Franchise Merchandise Store

Full-stack e-commerce web application for official IPL franchise merchandise built with **.NET 10 (ASP.NET Core Web API)**, **Azure Cosmos DB**, and **Angular (TypeScript)**.

## Architecture & Key Capabilities
* **Clean Architecture Modular Monolith:** `Domain`, `Application`, `Infrastructure`, and `Api` layers with strict business invariant enforcement.
* **Azure Cosmos DB Persistence:** Dedicated containers (`Products`, `ProductAudits`, `Carts`, `Orders`, `IdempotencyRecords`, `Users`, `Roles`) with partition keys chosen for single-partition point-reads and `ContinuationToken` pagination.
* **Optimistic Concurrency & Rollbacks:** Uses Cosmos DB `_etag` (`If-Match` / HTTP `412`) on price/stock edits and per-item optimistic retries with compensating stock rollbacks during concurrent checkouts.
* **Idempotency:** Client-generated UUID `X-Request-Id` headers for cart mutations and `OrderId` values for checkout retries.
* **Authentication & Dynamic RBAC:** Self-contained JWT Bearer authentication (`Sign Up` / `Login`) with admin-configurable Roles and Permissions.
* **Localization & Observability:** All currency values in **INR (`₹`)**, timestamps stored in **UTC** and displayed in **IST (`Asia/Kolkata`)**, RFC 7807 `ProblemDetails` errors, and `X-Correlation-Id` request tracing.

---

## Prerequisites
* **Windows Azure Cosmos DB Emulator** (or Docker Linux Cosmos DB Emulator)
* **Docker Desktop** (for running the `.NET 10` API and `dotnet test` container)
* **Node.js 22+** and **npm** (for the Angular frontend)

---

## Quick Start (Local Windows + Docker)

### 1. Start the Windows Azure Cosmos DB Emulator
Launch the emulator with network access enabled so the API Docker container can connect via `host.docker.internal`:

```powershell
& "\$env:ProgramFiles\Azure Cosmos DB Emulator\Microsoft.Azure.Cosmos.Emulator.exe" /AllowNetworkAccess /NoFirewall /Key=C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==
```

Wait for the Data Explorer to open at `https://localhost:8081/_explorer/index.html`.

### 2. Start the .NET 10 Web API (Docker)
From the repository root (`ipl-merch-store`):

```powershell
docker compose up --build
```
*(Alternatively: `docker build -t iplstore-api .` followed by `docker run --rm -it -p 5000:8080 --add-host=host.docker.internal:host-gateway iplstore-api`)*

* **API Base URL:** `http://localhost:5000/api/v1`
* **Health Check:** `http://localhost:5000/health`
* On startup, `CosmosDbInitializer` automatically creates `IplMerchStoreDb`, all 7 containers, composite indexes, demo users, and the 4 initial IPL products (`MI Jersey`, `CSK Cap`, `RCB Flag`, `KKR Signed Photo`).

### 3. Start the Angular Frontend
Open a second terminal tab in `frontend/`:

```powershell
cd frontend
npm install
npm start
```

Open **`http://localhost:4200`** in your browser.

---

## Seeded Demo Accounts (Password: `Password123!`)
* **Customer 1:** `asha@iplstore.in`
* **Customer 2:** `ravi@iplstore.in`
* **Store Admin:** `admin@iplstore.in`

---

## Running Automated Tests

### Backend Tests (xUnit)
```powershell
\$img = (Get-Content Dockerfile | Select-Object -First 1).Split(" ")[1]
docker run --rm -v "PWD:/src" -w /src img dotnet test tests/IplStore.Tests/IplStore.Tests.csproj --logger "console;verbosity=detailed"
```

### Frontend Tests (Angular / Vitest)
```powershell
cd frontend
npm test -- --watch=false
```

---

## Documentation
* [`docs/DESIGN.md`](docs/DESIGN.md) — System architecture and Architecture Decision Records (ADRs 1–4, including Multi-Tenancy evolution)
* [`docs/ASSUMPTIONS.md`](docs/ASSUMPTIONS.md) — Business rules, extra features beyond minimum scope, and trade-offs
* [`AI-USAGE.md`](AI-USAGE.md) — Summary of AI usage and manual verification adjustments
