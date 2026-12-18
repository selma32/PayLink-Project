# Quality Attributes Analysis

This document evaluates PayLink against three quality attributes: Performance, Availability, and Modifiability. The analysis is based on the current Phase 2 implementation.

## 1. Performance

### Design and implementation

- PayLink uses asynchronous operations (`async`/`await`) for I/O-bound work, including database access and biller communication. This helps avoid blocking request threads while waiting for external operations.
- Biller communication is isolated behind adapters, and a timeout is configured for biller requests. The configured timeout is 10 seconds.
- Daily payment totals are calculated through a repository/database query rather than loading all payment records into application memory and aggregating them there.
- Payment orchestration coordinates the workflow through service abstractions, keeping provider-specific communication outside the main use-case logic.

### Evidence and limitations

A load test was previously run against `GET /api/admin/settings`. It reported approximately 106 requests per second under that test setup. However, this endpoint does not execute the payment workflow or contact a biller.

Therefore, that result must **not** be presented as evidence that PayLink can process 106 payments per second. A separate load test against `POST /api/payments`, using representative billers and database conditions, is required to measure payment throughput and latency.

### Assessment

The implementation uses reasonable techniques for I/O-bound workloads and avoids unnecessary in-memory aggregation for the daily report. Actual payment throughput has not yet been established by the settings-endpoint test.

## 2. Availability

### Design and implementation

- Each external biller is accessed through its own adapter, helping isolate provider-specific behavior.
- Biller requests use a timeout. A timeout does not necessarily mean that the biller rejected the payment: the biller may have processed the request while its response was delayed or lost.
- In ambiguous cases, the payment can enter the `Unknown` state rather than being treated as definitively failed.
- `PaymentRequeryScheduler` periodically checks eligible `Unknown` payments. The configured re-query schedule is 1, 5, and 15 minutes, with a maximum of three attempts.
- An `Unknown` payment is not automatically refunded merely because its result is uncertain. The system waits for a confirmed outcome before deciding how to resolve the payment.
- Post-payment events are handled separately through the event-publishing and consumer components. Notification delivery also has retry handling.

### Evidence and limitations

The test `One_biller_down_does_not_prevent_other_payments` checks that a failure in one biller integration does not prevent payments through other billers from proceeding.

The current `InProcessEventBus` uses an in-memory channel. This means an event that has been published but not yet processed may be lost if the application stops or restarts. The current implementation therefore does not provide the durability guarantees of a persistent message broker.

Notification retry handling is separate from payment-state resolution. Exhausting notification retries should not be described as changing the payment result.

### Assessment

The `Unknown` state and scheduled re-query process help the system handle uncertain external outcomes safely. Separate biller adapters also reduce coupling between providers. However, the in-memory event mechanism remains a limitation because it does not guarantee that pending events survive an application restart.

## 3. Modifiability

### Design and implementation

- The Modular Monolith organizes the application into business-focused areas, helping developers locate and change related functionality.
- `PaymentOrchestrator` uses `IBillerPayer`, while the integration implementation uses `IBillerAdapter`. A new biller can therefore be added by implementing an adapter and connecting it to the integration flow, without placing provider-specific protocol logic inside the orchestrator.
- `IFeeStrategy` separates fee rules into strategy implementations.
- Fraud checks are organized using a Chain of Responsibility, allowing checks to be composed in a defined sequence.
- `IEventPublisher` separates event publishing from the current `InProcessEventBus` implementation, providing a possible extension point for a future message-broker implementation.

### Limitations and trade-offs

- `FeeCalculator` currently selects fee strategies using a `switch` statement and constructs the strategy implementations itself. It does not use a strategy registry or dependency-injection-based strategy selection. Adding many strategies may therefore require modifying the calculator.
- The modules remain part of one application and are deployed together.
- The architecture depends on developers maintaining the intended module boundaries and using the abstractions consistently.

### Assessment

The adapter, strategy, and event-publishing abstractions make several common changes easier, especially adding biller integrations and changing fee rules. The current strategy-selection logic and shared deployment model are areas that could be improved as the system grows.

## Conclusion

PayLink's current architecture provides a practical balance for the project's scope:

- **Performance:** asynchronous I/O and database-side aggregation support efficient request handling, but payment-specific load testing is still needed.
- **Availability:** biller isolation, the `Unknown` state, and scheduled re-querying help handle external failures safely; in-memory events remain a durability limitation.
- **Modifiability:** modules and interfaces isolate important responsibilities, although fee-strategy selection and the single deployment unit remain trade-offs.
