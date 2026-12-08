# Architecture

## Scope and data flow

This service is deliberately limited to the evaluation ledger case. One API project owns the HTTP controllers, three evaluation entities, EF Core context, and PostgreSQL migrations. One test project verifies domain rules and the HTTP/database flow. There are no general-purpose libraries, adapters, plugins, or event infrastructure.

`EvaluationCustomer` owns one or more `EvaluationAccount` records. An account stores its current decimal balance and active state. Every successful deposit, withdrawal, or transfer updates the affected balance and appends one `EvaluationLedgerEntry` in the same database transaction.

## Atomicity and idempotency

Mutations use serializable database transactions. A transfer validates both active account/customer states, matching currency, positive four-place decimal precision, and source funds before changing either balance. One transfer ledger row records both account IDs and a unique transaction number.

Transfers require `Idempotency-Key`. The unique nullable ledger index permits one key per committed transfer. A fingerprint binds the key to its source, target, and amount: an identical retry returns the prior transaction without applying it again; reuse with a different payload returns HTTP 409.

## Append-only history

`EvaluationLedgerDbContext` rejects entity updates and deletes for ledger entries. The PostgreSQL migration also installs a database trigger that rejects SQL-level `UPDATE` and `DELETE`. Transaction history is queried from the source account and transfer counterparty account, with stable newest-first pagination and optional UTC date, type, and amount filters.

## Reports

Daily, ISO-weekly (Monday to Monday), and monthly reports use UTC windows with an inclusive start and exclusive end. Deposits and incoming transfers contribute to inflow; withdrawals and outgoing transfers contribute to outflow. Net change is inflow minus outflow; the report also includes transaction count and current account balance.

## Persistence and API

The default local runtime provider is SQLite (`Data Source=financial_ledger_dev.db`), initialized with `EnsureCreatedAsync()` so local F5 startup does not require Docker or PostgreSQL. PostgreSQL remains supported: it is selected only when `DatabaseProvider=Postgres` is explicit and the configured host/port accepts a TCP connection within one second, then EF Core migrations are applied with `MigrateAsync()`. Otherwise startup uses the SQLite file. Docker Compose explicitly selects PostgreSQL and connects to its `postgres` service. In the `Testing` environment, application startup still leaves database registration and initialization to the test host; the integration suite continues to provide its isolated in-memory SQLite context. Swagger UI and OpenAPI are exposed at `/swagger` and `/openapi/v1.json`.

## Evaluation UI and deployment boundary

The API serves the static LedgerOne evaluation page from `wwwroot` at `/` using the default-file and static-file middleware. Its browser client uses relative API paths, checks that the current page is an HTTP(S) origin, and attaches `X-Client-Binding: FinancialLedger-Internal-UI` to API requests. This keeps the UI's requests same-origin and blocks direct `file://` use. Context-menu and developer-tools shortcut suppression are only deterrents: neither the header nor the UI is authentication, authorization, or a security boundary. Do not expose this demo to untrusted networks or use it for production data.

The page uses the customer/account, mutation, transfer, ledger-history, and report APIs. Program-level GET routes provide `/api/ledger/{transactionNumber}` for a single transaction receipt and `/api/accounts/{accountId}/report?period=daily|weekly|monthly` with `completedCount`, `failedCount`, and `currentBalance`; the controller's existing `/api/accounts/{accountId}/reports/{period}` endpoint remains available. The current transaction status model only records `Completed`, so `failedCount` is zero until failed ledger entries are supported.

The UI displays the evaluation-only notice in both top and bottom banners. This labeling is a usage notice, not an access-control mechanism.
