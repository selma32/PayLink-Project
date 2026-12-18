# ADR 2: How the modules talk to each other

Status: Accepted (updated for Phase 2 implementation)

## Context
PayLink is one deployable application split into modules (Accounts, Billers, Payments, Fees, Fraud,
Integrations, Events, Notifications, Reconciliation). We have to decide how one module asks another to do something.
Money operations must be exact and in order. Post-payment work (notifications and agent commission) can happen
shortly after and must not slow down or fail a payment.

## Options considered
1. Direct calls through interfaces inside the application, for everything.
2. Direct calls for the money path, and asynchronous events through an in-process event bus
   (`InProcessEventBus` backed by `System.Threading.Channels.Channel<PaymentEvent>`).
3. Direct calls for the money path, and events through an external message broker (for example RabbitMQ)
   running in Docker Compose.
4. Separate services that call each other over HTTP.

## Decision
Option 2 for Phase 2, behind the `IEventPublisher` interface so Option 3 can be dropped in later.
- Modules call each other through small interfaces (for example `IWalletService`, `IBillerAdapter`,
  `IPaymentNotifier`). A module never reaches into another module's classes or tables.
- The payment path (fee, fraud checks, hold, biller call, charge) is synchronous, so its result is known
  immediately and stays in one database transaction where money moves.
- After a payment finishes (`Completed`, `Failed`, or `Processing`), `EventPaymentNotifier` publishes a
  `PaymentEvent` to `InProcessEventBus` and returns immediately. `PaymentEventConsumer` (a `BackgroundService`)
  reads events and runs `PaymentEventProcessor` to credit agent commission (for `Completed`) and send
  notifications, retrying up to 5 times on unexpected errors. A failed notification is retried 3 times and
  then marked `Undelivered`; it never changes the payment result.
- Consumers are idempotent: `CommissionService` allows one commission per payment, and `PaymentEventProcessor`
  checks whether a notification with the same payment ID and template already exists before sending.
- Reconciliation is triggered separately through the admin endpoints (`/api/admin/reconciliation/...`) when a
  biller settlement file is uploaded.

## Consequences
- Good: a slow SMS sender or a transient failure in post-payment work cannot block or fail a payment.
- Good: simpler local setup and deployment—no extra broker container is required in `docker-compose.yml`.
- Good: `IEventPublisher` isolates the transport, so swapping in RabbitMQ or another broker later does not
  require changing payment code.
- Cost: events live in memory while waiting in the channel, so queued events are lost if the API restarts
  before `PaymentEventConsumer` processes them. Moving to an external broker (Option 3) with durable queues
  would solve this for production.
- Option 4 was rejected: separate services would add network failures and distributed transactions to the
  money path with no benefit for a team of four and one database.