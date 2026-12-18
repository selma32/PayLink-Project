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
Check it works:

```bash
curl http://localhost:8080/health          # healthy
curl http://localhost:8080/api/admin/settings   # fee and limit values
```

Stop and remove everything: `docker compose down -v`

## Run the tests

You need the .NET 10 SDK and Docker running (the integration tests start a PostgreSQL container).
Start the local database first: `docker compose up -d db` (one test uses it directly).

```bash
dotnet test PayLink.slnx
```

## What is in the API

| Area | Endpoints |
|---|---|
| Health | `GET /health` |
| Biller catalog (customer) | `GET /api/billers`, `GET /api/billers/services/{id}` |
| Biller catalog (admin) | `POST/PUT/PATCH /api/admin/billers/...` |
| Fees and limits (admin) | `GET /api/admin/settings`, `PUT /api/admin/settings/{key}` |
| Reconciliation (admin) | `POST /api/admin/reconciliation/files?billerCode=..&date=..` (body: settlement JSON), `POST .../files/{id}/run`, `GET .../files/{id}` |
| Notifications (admin) | `GET /api/admin/notifications?status=Undelivered&take=50` |

Admin calls read the acting admin from the `X-Admin-Id` header until real authentication is merged.

## Project layout

```
src/PayLink.Api/        the API, one folder per module
  Accounts/             users, wallets, ledger (balance is never stored, it is summed from entries)
  Billers/              biller catalog
  Integrations/         biller adapters and factory
  Fees/                 fee strategies, agent commission, admin-editable settings
  Fraud/                chain of fraud checks
  Payments/             payment state machine, orchestration, re-query scheduler
  Events/               in-process event bus and consumer for post-payment work
  Notifications/        templates, SMS and push senders, retry service
  Reconciliation/       settlement file parsing and daily reconciliation
  Data/                 DbContext, migrations, audit log
src/MockElectroCo/      mock electricity biller for local runs and tests
src/MockAquaCo/         mock water biller (SOAP/XML) for local runs and tests
src/MockTopUpNet/       mock mobile top-up biller (async callback) for local runs and tests
tests/PayLink.Tests/    unit and integration tests
docs/                   design diagrams, architecture decisions (docs/adr), prompt log, pattern notes, report
```

## How we work

Features are built test-first: the commit history shows a failing test, then the code, then the cleanup.
Every pull request is reviewed by another team member. CI runs build, format check, tests with coverage,
then deploys the `main` branch with a health check and an automatic rollback.

# Note
If you get "port is already allocated" for 5432, another PostgreSQL is running on your machine. Stop it, or stop
any other PayLink containers with `docker compose down`.