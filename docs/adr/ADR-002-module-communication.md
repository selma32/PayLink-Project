# ADR 2: How the modules talk to each other

Status: Accepted (updated for Phase 2 implementation)

## Context
PayLink is a modular monolith. Modules communicate through interfaces. Money operations must remain synchronous and consistent, while post-payment notifications and reconciliation work can run asynchronously.

## Options considered
1. Direct calls through interfaces for all operations.
2. An in-process event bus using System.Threading.Channels.
3. An external message broker such as RabbitMQ.
4. Separate services communicating over HTTP.

## Decision
Use synchronous interface-based communication for the payment and money path, and asynchronous messaging through `IEventPublisher` for background work.

RabbitMQ is the configured event transport in Docker Compose:
- `RabbitMqPublisher` publishes payment events and reconciliation requests.
- `RabbitMqConsumer` consumes both queues and delegates processing to the relevant services.
- Queues are durable and messages are published as persistent.
- Consumers acknowledge successfully processed messages and reject messages after three failed attempts.
- Payment and reconciliation processing remain idempotent where applicable.

The publisher logs broker errors rather than allowing post-payment publishing failures to fail a completed payment.

## Consequences
- Good: asynchronous work does not block the payment path.
- Good: payment and reconciliation events use a separate broker.
- Good: `IEventPublisher` isolates payment code from the messaging transport.
- Cost: fire-and-forget publishing can lose an event if publishing fails; production reliability can be improved with an outbox pattern.
- Cost: messages that fail all processing attempts are rejected and are not automatically requeued.
- Separate services were rejected because they would add unnecessary network and distributed-transaction complexity for this project.