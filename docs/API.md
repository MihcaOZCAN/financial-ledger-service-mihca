# API

Base URL: `http://localhost:8080` in Docker Compose, or the URL reported by `dotnet run`.

The evaluation UI is served from `/`. Its same-origin browser requests include `X-Client-Binding: FinancialLedger-Internal-UI`; this is an interface binding/deterrent only, not authentication.

All amounts are JSON decimal numbers with at most four fractional digits. Account currency is a three-letter uppercase code. Responses use string values for transaction type and status.

## Customers and accounts

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/api/customers` | Create a customer |
| `GET` | `/api/customers?page=1&pageSize=50&search=` | Search/list customers with pagination |
| `GET` | `/api/customers/{customerId}` | Read a customer |
| `PUT` | `/api/customers/{customerId}` | Update name/contact details |
| `PATCH` | `/api/customers/{customerId}/status` | Activate/deactivate a customer |
| `POST` | `/api/customers/{customerId}/accounts` | Open another account for the customer |
| `GET` | `/api/customers/{customerId}/accounts` | List the customer's accounts |
| `GET` | `/api/accounts/{accountId}` | Read account status and current balance |
| `PATCH` | `/api/accounts/{accountId}/status` | Activate/deactivate an account |

Create customer:

```json
{ "name": "Example Customer", "email": "finance@example.test", "phone": "+905551112233" }
```

Open account:

```json
{ "currencyCode": "TRY" }
```

Status body:

```json
{ "isActive": false }
```

Inactive customers cannot open accounts; inactive customers or accounts cannot transact.

## Deposit and withdrawal

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/api/accounts/{accountId}/deposit` | Deposit funds |
| `POST` | `/api/accounts/{accountId}/withdraw` | Withdraw funds |

```json
{ "amount": 1250.2500, "description": "Invoice receipt" }
```

Amounts must be positive, have no more than four decimal places, and withdrawals cannot exceed the available balance. Each successful operation returns a unique `transactionNumber` and `Completed` status.

## Transfer

`POST /api/transfers` requires an `Idempotency-Key` header (1–100 characters):

```http
Idempotency-Key: payment-batch-2026-001
Content-Type: application/json
```

```json
{
  "sourceAccountId": "00000000-0000-0000-0000-000000000001",
  "targetAccountId": "00000000-0000-0000-0000-000000000002",
  "amount": 125.3750,
  "description": "Internal settlement"
}
```

The transfer is atomic, requires active parties and matching currency, and returns both resulting balances. Repeating the same key and payload returns the original transaction with `isReplay: true`. Reusing the key for another payload returns `409 Conflict`.

## Ledger history

`GET /api/accounts/{accountId}/ledger` supports:

- `fromUtc`, `toUtc` — inclusive UTC timestamp bounds.
- `type` — `Deposit`, `Withdrawal`, or `Transfer`.
- `minAmount`, `maxAmount` — inclusive amount bounds.
- `page` (default 1), `pageSize` (default 50, maximum 100).

Results are newest-first with stable transaction-number tie-breaking. Transfer entries appear in both involved account histories with `Incoming`/`Outgoing` direction appropriate to that account. There is intentionally no update/delete endpoint.

`GET /api/ledger/{transactionNumber}` returns the receipt details for one ledger entry.

## Reports

`GET /api/accounts/{accountId}/reports/{period}` accepts `daily`, `weekly`, or `monthly`. Optional `asOfUtc` makes report windows reproducible. Windows are UTC and end-exclusive. A weekly window is ISO Monday 00:00 through the following Monday 00:00.

The existing plural route returns `inflow`, `outflow`, `netChange`, transaction count, current balance, and the window boundaries. The UI also uses `GET /api/accounts/{accountId}/report?period=daily|weekly|monthly`, which returns those values as `inflow`, `outflow`, `netChange`, `completedCount`, `failedCount`, `currentBalance`, and UTC window boundaries. The current model only stores completed ledger entries, so `failedCount` is zero.

## Errors and API documentation

- `400 Bad Request`: invalid amount, query, or request shape.
- `404 Not Found`: customer/account does not exist.
- `409 Conflict`: insufficient funds, inactive participant, currency mismatch, or conflicting idempotency-key reuse.

Swagger UI is at `/swagger`; the OpenAPI JSON is at `/openapi/v1.json`.

**Evaluation/demo only:** Commercial use and unauthorized distribution are prohibited. The UI's same-origin behavior, binding header, and source-inspection deterrents do not provide authentication or production security.
