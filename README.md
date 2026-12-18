# PayLink

A bill-payment and wallet backend (ASP.NET Core, PostgreSQL, Docker). Customers top up a wallet and pay electricity, water, mobile and internet bills through biller integrations.

## Run it (two commands)

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/) running.

```bash
git clone https://github.com/selma32/PayLink-Project.git && cd PayLink-Project
docker compose up --build -d api
```

This starts PostgreSQL, RabbitMQ, the mock billers, and the API. The API waits for its dependencies to become healthy before starting.

The first start takes a few seconds. Check the API health:

```bash
curl http://localhost:8080/health
curl http://localhost:8080/api/admin/settings
```

Stop and remove everything:

```bash
docker compose down -v
```

### Troubleshooting

If you get "port is already allocated" for port 5432, another PostgreSQL instance may be running. Stop it, or stop any other PayLink containers with `docker compose down`.

If the API is not ready immediately after startup, wait a few seconds and check `/health` again.

## Run the tests

You need the .NET 10 SDK and Docker running. Integration tests use a PostgreSQL container.

Start the local database first:

```bash
docker compose up -d db
```

Then run:

```bash
dotnet test PayLink.slnx
```

## Run the mock billers locally

The three mock billers are included in Docker Compose and start with the API. To run them individually outside Docker Compose:

```bash
dotnet run --project src/MockElectroCo
dotnet run --project src/MockAquaCo
dotnet run --project src/MockTopUpNet
```

The mock billers provide different integration scenarios:

- MockElectroCo: electricity, REST JSON.
- MockAquaCo: water, XML, slow responses and error codes.
- MockTopUpNet: mobile top-up with delayed callbacks.

The mocks accept `delay` and `fail` options for slow and failing answers. MockTopUpNet also accepts `duplicate` to send the callback twice.

## What is in the API

The full API description is in `docs/openapi.json`. When the API runs in Development mode, it is also served at `/openapi/v1.json`.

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

```text
src/PayLink.Api/        the API, one folder per module
  Accounts/             users, wallets, ledger, refunds
  Billers/              biller catalog
  Integrations/         biller adapters and factory
  Fees/                 fee strategies, agent commission, admin-editable settings
  Fraud/                chain of fraud checks
  Payments/             payment state machine, orchestration, re-query scheduler, reports
  Events/               event publishing, RabbitMQ and in-process consumers
  Notifications/        templates, SMS and push senders, retry service
  Reconciliation/       settlement file parsing and daily reconciliation
  Data/                 DbContext, migrations, audit log
src/MockElectroCo/      mock electricity biller
src/MockAquaCo/         mock water biller
src/MockTopUpNet/       mock mobile top-up biller
tests/PayLink.Tests/    unit and integration tests
scripts/                load test (PowerShell)
docs/                   design diagrams, architecture decisions, pattern notes and reports
```

## Design patterns

| Pattern | Where |
|---|---|
| State | `src/PayLink.Api/Payments/` |
| Chain of Responsibility | `src/PayLink.Api/Fraud/` |
| Adapter, Factory | `src/PayLink.Api/Integrations/` |
| Strategy | `src/PayLink.Api/Fees/` (see `docs/patterns/strategy.md`) |

The table with module owners and main files is in `docs/patterns.md`.

## How we work

Features are built test-first. Every pull request is reviewed by another team member. CI runs the build, formatting check, and tests with coverage. The `main` branch pipeline also builds and deploys the API using Docker Compose, checks its health, and rolls back if the health check fails.