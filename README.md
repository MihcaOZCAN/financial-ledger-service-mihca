# Financial Ledger Service

A compact, case-specific .NET 10 API for customer accounts, decimal-safe ledger operations, append-only transaction history, and period reports.

> **EVALUATION / DEMO BUILD — Ticari kullanım ve yetkisiz dağıtım yasaktır.**
> This evaluation interface is served by the API itself at `/` and sends relative, same-origin requests. The `X-Client-Binding` header and disabled browser context-menu/source shortcuts are demo deterrents, not authentication or protection against a determined user. Do not expose this evaluation service or use it for real funds or production customer data.

## Structure

- `src/FinancialLedger.Api`: ASP.NET Core API, EF Core model/context, PostgreSQL provider, controllers, and migrations.
- `tests/FinancialLedger.Tests`: focused unit and HTTP integration tests (SQLite in-memory).

## Run locally

Local development defaults to SQLite at `Data Source=financial_ledger_dev.db`; no Docker or PostgreSQL service is required. The database is created automatically on startup. To request PostgreSQL explicitly, set `DatabaseProvider=Postgres` and configure `ConnectionStrings__Ledger`. The API probes the configured PostgreSQL host/port for up to one second; if it is unavailable, startup falls back to the local SQLite database. PostgreSQL migrations run only when the explicit provider is reachable.

```powershell
dotnet restore
dotnet run --project src/FinancialLedger.Api
```

The API applies EF Core migrations when it connects to PostgreSQL. Open the LedgerOne evaluation UI at `/`, Swagger UI at `/swagger`, or the OpenAPI document at `/openapi/v1.json`. The UI must be opened from the API's own HTTP(S) origin; opening the file directly is blocked.

## Run with Docker Compose

Set a local PostgreSQL password, then start the API and database:

```powershell
$env:POSTGRES_PASSWORD = "choose-a-local-development-password"
docker compose up --build
```

The API is available at `http://localhost:8080`. Compose waits for PostgreSQL health before starting the API. Use a managed secret and a non-development password outside local evaluation.

## Tests

```powershell
dotnet test tests/FinancialLedger.Tests/FinancialLedger.Tests.csproj --configuration Release
```

Tests use a private SQLite in-memory database and do not require Docker or a running PostgreSQL instance.

## API overview

The evaluation UI covers customer create/search/update/status, account opening/status, deposits, withdrawals, transfers with generated idempotency keys, filtered/paged ledger history, transaction receipts, and daily/weekly/monthly reports. See [docs/API.md](docs/API.md) for endpoint paths, request examples, filters, status codes, and report semantics. The ledger records are append-only; corrections must be represented by a new compensating transaction, not mutation or deletion.

The report's `failedCount` is currently zero because the ledger model records only completed transactions. The demo has no authentication and must not be treated as a production financial system.
