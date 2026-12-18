# PayLink

A bill-payment and wallet backend (ASP.NET Core, PostgreSQL, Docker). Customers top up a wallet and pay
electricity, water, mobile and internet bills through biller integrations.

## Run it (two commands)

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/) running.

```bash
git clone https://github.com/selma32/PayLink-Project.git && cd PayLink-Project
docker compose up --build -d api
```

This starts PostgreSQL and the API, and creates the database tables automatically.
The first start takes a few seconds (the API waits for the database and creates the tables), so if the first
health check shows an empty reply, wait about 20 seconds and try again.

```bash
curl http://localhost:8080/health               # "healthy"
curl http://localhost:8080/api/admin/settings   # fee and limit values
```

Stop and remove everything: `docker compose down -v`

### Troubleshooting

If you get "port is already allocated" for 5432, another PostgreSQL is running on your machine. Stop it, or stop
any other PayLink containers with `docker compose down`.

## Run the tests

You need the .NET 10 SDK and Docker running (the integration tests start a PostgreSQL container).
Start the local database first: `docker compose up -d db` (one test uses it directly).

```bash
dotnet test PayLink.slnx
```

## Run the mock billers locally

The three billers are small separate programs, used for local runs and tests. They are not part of Docker Compose.

```bash
dotnet run --project src/MockElectroCo    # electricity, REST JSON (http://localhost:5162)
dotnet run --project src/MockAquaCo       # water, XML, slow, error codes (http://localhost:5022)
dotnet run --project src/MockTopUpNet     # mobile top-up, delayed callback (http://localhost:5299)
```

The mocks accept `delay` and `fail` options for slow and failing answers. MockTopUpNet also accepts `duplicate`
to send the callback twice.

## What is in the API

The full description is in `docs/openapi.json`. When the API runs in Development mode it is also served at
`/openapi/v1.json`.

| Area | Endpoints |
|---|---|
| Health | `GET /health` |
| Accounts | `POST /api/accounts/register` |
| Wallet | `GET /api/customers/{customerId}/wallet`, `GET /api/customers/{customerId}/transactions` |
| Top-up | `POST /api/topups` |
| Verification | `POST /api/customers/{customerId}/verification-requests`, `GET .../verification-requests/latest`, `POST /api/verification-requests/{requestId}/approve`, `POST .../reject` |
| Biller catalog (customer) | `GET /api/billers`, `GET /api/billers/services/{id}` |
| Payments | `POST /api/payments/inquiry`, `POST /api/payments`, `GET /api/payments/{reference}` |
| Refunds | `POST /api/customers/{customerId}/refund-requests`, `GET .../refund-requests/latest`, `GET /api/refund-requests/pending`, `POST /api/refund-requests/{requestId}/approve`, `POST .../reject` |
| Support | `GET /support/payments/{reference}` (payment with its status history) |
| Biller callbacks | `POST /api/callbacks/topupnet` |
| Biller catalog (admin) | `POST /api/admin/billers`, `PUT /api/admin/billers/{id}`, `PATCH .../{id}/active`, `POST .../{billerId}/services`, `PUT .../services/{id}`, `PATCH .../services/{id}/active` |
| Fees and limits (admin) | `GET /api/admin/settings`, `PUT /api/admin/settings/{key}` |
| Reconciliation (admin) | `POST /api/admin/reconciliation/files?billerCode=..&date=..` (body: settlement JSON), `POST .../files/{id}/run`, `GET .../files/{id}` |
| Notifications (admin) | `GET /api/admin/notifications?status=Undelivered&take=50` |
| Reports (admin) | `GET /api/admin/reports/daily-totals` |

Admin calls read the acting admin from the `X-Admin-Id` header until real authentication is merged.

## Project layout

```
src/PayLink.Api/        the API, one folder per module
  Accounts/             users, wallets, ledger (balance is never stored, it is summed from entries), refunds
  Billers/              biller catalog
  Integrations/         biller adapters and factory
  Fees/                 fee strategies, agent commission, admin-editable settings
  Fraud/                chain of fraud checks
  Payments/             payment state machine, orchestration, re-query scheduler, reports
  Events/               in-process event bus and consumer for post-payment work
  Notifications/        templates, SMS and push senders, retry service
  Reconciliation/       settlement file parsing and daily reconciliation
  Data/                 DbContext, migrations, audit log
src/MockElectroCo/      mock electricity biller for local runs and tests
src/MockAquaCo/         mock water biller (SOAP/XML) for local runs and tests
src/MockTopUpNet/       mock mobile top-up biller (async callback) for local runs and tests
tests/PayLink.Tests/    unit and integration tests
scripts/                load test (PowerShell)
docs/                   design diagrams, architecture decisions (docs/adr), prompt log, pattern notes, report
```

## Design patterns

| Pattern | Where |
|---|---|
| State | `src/PayLink.Api/Payments/` |
| Chain of Responsibility | `src/PayLink.Api/Fraud/` |
| Adapter, Factory | `src/PayLink.Api/Integrations/` |
| Strategy | `src/PayLink.Api/Fees/` (note: `docs/patterns/strategy.md`) |

The table with owners and main files is in `docs/patterns.md`.

## How we work

Features are built test-first: the commit history shows a failing test, then the code, then the cleanup.
Every pull request is reviewed by another team member. CI runs build, format check, tests with coverage,
then deploys the `main` branch with a health check and an automatic rollback.