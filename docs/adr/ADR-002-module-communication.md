# ADR 2: How the modules talk to each other

Status: Accepted

## Context
PayLink is one deployable application split into modules (Accounts, Billers, Payments, Fees, Fraud,
Integrations, Notifications, Reconciliation). We have to decide how one module asks another to do something.
Money operations must be exact and in order. Notifications and reconciliation can happen a little later
and must not slow down or fail a payment.

## Options considered
1. Direct calls through interfaces inside the application, for everything.
2. Direct calls for the money path, and events through a message broker for Notifications and Reconciliation.
3. Separate services that call each other over HTTP.

## Decision
Option 2.
- Modules call each other through small interfaces (for example `IWalletService`, `IBillerAdapter`).
  A module never reaches into another module's classes or tables.
- The payment path (fee, fraud checks, hold, biller call, charge) is synchronous, so its result is known
  immediately and it stays in one database transaction where money moves.
- Notifications and Reconciliation react to events (payment completed, payment failed) published to a
  message broker that runs in docker compose. A failed notification is retried 3 times and then marked
  Undelivered; it never changes the payment result.

## Consequences
- Good: a slow SMS sender or a broken settlement file cannot block or fail a payment.
- Good: the broker can be replaced behind the publish interface without touching the payment code.
- Cost: one more container to run, and events can arrive twice, so consumers must ignore duplicates.
- Option 3 was rejected: separate services would add network failures and distributed transactions to the
  money path with no benefit for a team of four and one database.