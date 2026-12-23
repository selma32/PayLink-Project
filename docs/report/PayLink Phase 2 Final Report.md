# PayLink Phase 2: Final Report

Team: Shrouk, Salma Fathy, Salma Ahmed and Sohila.

## Page budget

| Section | Owner | Pages |
| --- | --- | --- |
| 1 Overview | B | 0.5 |
| 2 Architecture and quality attributes | B | 2 |
| 3 Wallet and ledger | A | 2 |
| 4 Payment life cycle and the 8 hard cases | B | 3 |
| 5 Biller integration and the ElectroCo v2 change | C | 2.5 |
| 6 Fees, notifications, reconciliation, pipeline and load test | D | 2.5 |
| 7 Deployment options | B | 1 |
| 8 Patterns, AI use and known limits | all | 1 |
| **Total** |  | **14.5** |

## 1. Overview

PayLink lets a customer pay utility and mobile bills from a wallet. A payment is checked for fraud, the money is held, the biller is asked to pay, and the wallet is charged only when the biller confirms. The hard part is that billers are slow, sometimes silent, and sometimes send the same answer twice, so the system must never lose, duplicate or refund money wrongly. This report covers the four lanes: wallet and ledger (A), payment processing and fraud (B), billers (C), and fees, notifications, reconciliation and delivery (D).

## 2. Architecture and quality attributes

**\[FILL IN\]** Summary of ADR 1 (architecture style) and the one-page analysis of performance, availability and modifiability (your task 10). Link it to the measured results: the load test in section 6 (performance), the resilience test in section 4 (availability) and the hard case 8 file list in section 5 (modifiability).

## 3. Wallet and ledger design (Person A)

**Page budget: 2.** It must contain: why the balance is derived from ledger entries and there is no balance column; the hold, charge and release operations with wallet-version locking; the audit record per ledger transaction; and the **coverage results** from the CI pipeline (requirement NFR-6 asks for at least 70% line coverage on domain logic).

## 4. Payment life cycle and the 8 hard cases (Person B)

### 4.1 The life cycle

A payment is always in exactly one of eight states, and moves only along the transitions of section 2.5 of the brief.

| From | To | When |
| --- | --- | --- |
| Initiated | FundsHeld | Fraud checks pass and the wallet holds the total |
| Initiated | Rejected | A fraud rule fails or the funds are not enough |
| FundsHeld | SentToBiller | The request is sent to the biller |
| SentToBiller | Completed | The biller confirms |
| SentToBiller | Failed | The biller refuses |
| SentToBiller | Unknown | No answer within 10 seconds |
| Unknown | Completed | A later re-query, callback or settlement file confirms |
| Unknown | Failed | A later answer refuses |
| Failed | Refunded | The hold is released back to the wallet |

`Completed`, `Rejected` and `Refunded` are final. `Unknown` can never go straight to `Refunded`: while the answer is not known, the money stays held and is never returned automatically.

The orchestrator runs the steps in a fixed order: find the service, calculate the fee, create the payment (or return the existing one for a repeated key), run the fraud chain, hold the funds, send to the biller with a 10-second limit, then apply the answer. On success the wallet is charged and the customer is notified. On a refusal the hold is released, the payment moves `Failed` then `Refunded`, and the customer receives the reason. On a time-out the payment becomes `Unknown`, the hold stays, and a persisted scheduler asks the biller again after 1, 5 and 15 minutes. If the third answer is still missing the payment stays `Unknown` and waits for reconciliation.

### 4.2 How correctness is enforced

- **One gate for every status change.** All changes go through `Payment.MoveTo`, which checks the transition table, writes a history row, and only then changes the status. `PaymentStateMachineTests` checks all 64 pairs of states: 9 allowed and 55 refused.
- **Fraud checks as a chain.** Blocked account, velocity (more than 5 payments in 60 seconds), single payment range (5.00 to 10,000.00 EGP) and daily limit (5,000 basic, 30,000 verified). The first failing rule rejects the payment with its own reason, and no money is held.
- **No duplicate payment.** The database has a unique index on customer and idempotency key, and a hash of the request catches the same key sent with a different amount or bill reference.

### 4.3 Results of the 8 hard cases

| # | Hard case | How the system handles it | What the automated tests show |
| --- | --- | --- | --- |
| 1 | The same payment is sent twice | Same key and same data returns the original payment; same key with other data is refused | `PaymentServiceTests` (same data returns the original; a different amount or bill reference is refused); `Repeated_request_does_not_call_biller_twice` |
| 2 | The biller does not answer within 10 seconds | Payment becomes `Unknown`, hold stays, re-query at 1, 5 and 15 minutes | `Timeout_makes_payment_unknown_and_keeps_hold`; `Biller_exception_is_treated_as_unknown`; `Scheduler_RequeriesUnknownPayment_AndCompletesItOnSuccess`; `RequeryPolicyTests` (three attempts); `ElectroCoClientTests` (time-out) |
| 3 | The biller refuses the payment | Hold released, payment `Refunded`, reason sent to the customer | `Refused_payment_releases_hold_and_becomes_refunded`: one hold, one release of the full total, no charge, and one failure notice carrying the biller’s reason; `AquaCoClientTest` for overpayment refusal |
| 4 | Two payments at the same moment, one balance | Wallet-version locking: only one hold succeeds | `WalletConcurrencyTests`: 500 EGP and two 352.50 EGP bills, 20 rounds on real PostgreSQL; each round one `Held` and one `InsufficientFunds`, available 147.50, held 352.50, never negative |
| 5 | A notification cannot be delivered | 3 retries, then the notification is marked `Undelivered` | `NotificationRetryServiceTests`: all attempts failing gives `Undelivered` after 4 attempts (the first plus 3 retries); success on the second attempt gives `Delivered` |
| 6 | TopUpNet calls back twice, or with a conflicting answer | The money operation runs once; a late failure never changes a completed payment | `TopUpNetCallbackHandlerTests`: a second success is ignored and logged; a failed callback after `Completed` is a logged conflict that changes nothing; a failure releases the hold and ends `Refunded`; an early or unknown callback is ignored |
| 7 | The settlement file disagrees with our records | The reconciliation job flags each difference; it does not change money | `ReconciliationServiceTests` flag: entry with no payment, completed payment missing from the file, amount mismatch, failed payment that was settled, and `Unknown` payments (kept `Unknown`); `ReconciliationProcessorTests` save the differences |
| 8 | A new biller is added | Only the integration module and configuration change | The evidence is the pull request’s list of changed files, not a test: tests/Integration|

**Result of the last test run: ** (date, number passed and failed from `dotnet test`). Hard case 4 and the callback tests need PostgreSQL running; the test database must be named with the suffix `_test`.

### 4.4 Known limits

- Two payments can still pass the transition check at the same time before either one saves. The state machine alone does not stop this; a concurrency token on the payment row would.
- The re-query scheduler does not claim a payment before processing it, so it is safe with one API instance but not yet with several (see section 7).
- The velocity rule blocks the account from inside the fraud chain, so one rule has a side effect while the others only read.

## 5. Biller integration and the ElectroCo v2 change (Person C)

**Page budget: 2.5.** It must contain: the adapter interface and factory; the three billers (ElectroCo REST JSON with a 10-second time-out, AquaCo XML, TopUpNet with delayed callbacks); how hard cases 2, 3, 6 and 8 reach the biller side; and the ElectroCo v2 change (new field names, piasters, signing).

## 6. Fees, notifications, reconciliation, pipeline and load test (Person D)

**Page budget: 2.5.** It must contain: the fee calculator (Strategy) and the agent commission; the notification module and its retry rule; settlement parsing and reconciliation; the pipeline (coverage, image build, deploy on main, health check, rollback); and the **load test result for 100 payments per second** (requirement NFR-2), with the numbers measured. 

The project has RabbitMQ configured through Docker Compose, with payment events published through the event-publishing abstraction. A RabbitMqConsumer receives payment events and passes them to PaymentEventProcessor, which handles agent commissions and triggers notifications. These tasks are handled asynchronously so that the payment request does not have to wait for SMS or push delivery. If notification delivery fails, it is retried three times with delays of 1, 2 and 4 seconds, then marked Undelivered. Notification failure does not reverse or change a completed payment.

## 7. Deployment options

We run the API and its PostgreSQL database with docker compose on one machine; the mock billers are for testing only and are not deployed. Compared with the alternatives:

|  | Local (compose) | Virtual machine | Managed containers |
| --- | --- | --- | --- |
| Cost per month | 0 cloud cost | about 15 USD | about 48 USD |
| Scaling | Bigger machine only | Resize or add a VM by hand | Add tasks, by rule or by hand |
| Main risk | One machine, not reachable by customers | We maintain OS, backups and TLS | Bill grows with load, more parts to set up |

Prices are AWS list prices in us-east-1 for compute only, checked on 18 December 2026; the full workings are on the deployment comparison page. Before running more than one API instance we must fix three things in our own code: the scheduler claims no payment before processing it, the event bus is in-process, and migrations run at startup. We recommend keeping the local deployment for this phase, a single VM as the cheapest live step, and managed containers only after those fixes and the load test.

## 8. Patterns, AI use and known limits

# Patterns and where they live in the repository

| Pattern | Owner | Folders | Main files |
|---|---|---|---|
| State | Salma Fathy | `src/PayLink.Api/Payments/`, `tests/PayLink.Tests/Payments/` | `PaymentState.cs`, `PaymentStateMachine.cs`, `Payment.cs`, `PaymentStatusHistory.cs`, `PaymentStateMachineTests.cs` |
| Chain of Responsibility | Salma Fathy | `src/PayLink.Api/Fraud/`, `tests/PayLink.Tests/Fraud/` | `FraudHandler.cs`, `FraudChainBuilder.cs`, `BlockedAccountRule.cs`, `VelocityRule.cs`, `SingleAmountRule.cs`, `DailyLimitRule.cs` |
| Factory | Salma Kandil | `src/PayLink.Api/Integrations/` | `BillerAdapterFactory.cs`; note: `docs/patterns/factory.md` |
| Strategy | Sohila Maher | `src/PayLink.Api/Fees/`, `tests/PayLink.Tests/Fees/` | `IFeeStrategy.cs`, `FixedFeeStrategy.cs`, `PercentageFeeStrategy.cs`, `TieredFeeStrategy.cs`, `FeeCalculator.cs`; note: `docs/patterns/strategy.md` |


### How we used AI

The prompt log has 14 entries so far. Entries 1 to 7 are from the requirements stage. Entries 8 to 14 are from this phase: 6 were fixed and 1 was accepted. In every fixed entry we found the problem by running the code or reading it against the brief, for example a test file saved in the wrong folder that made the build fail, commands written for the wrong shell, a pipeline that started a service with an empty Dockerfile, and a merge that opened an editor and swallowed the next commands. **\[FILL IN\]** Add your own entries and update the counts before export.
