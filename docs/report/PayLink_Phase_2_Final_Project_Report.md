# PayLink Phase 2 -- Final Project Report

**PayLink -- FinTech Wallet and Bill Payment Platform** · Phase 2 (final
system)

  -----------------------------------------------------------------------
  Name                    Student ID              Role
  ----------------------- ----------------------- -----------------------
  Shrouk Essam            20242181                Accounts and Wallet

  Salma Fathy             20242164                Payment Processing and
                                                  Fraud

  Salma Ahmed             20242159                Biller Catalog and
                                                  Integration

  Sohila Maher            20242174                Fees, Notifications,
                                                  Reconciliation and
                                                  DevOps
  -----------------------------------------------------------------------

## Executive Summary

PayLink is a FinTech wallet and bill-payment platform that lets
customers pay utility and mobile bills from their wallet balances. The
system coordinates payment processing, fraud checks, wallet operations,
external biller integrations, fees, notifications and reconciliation.

Phase 2 implements a reliable payment life cycle and handles the
difficult situations in the brief: duplicate requests, biller timeouts,
concurrent wallet operations, failed notifications, duplicate callbacks,
settlement differences and a new biller. The application is a modular
monolith with hexagonal principles at the integration boundaries. It
uses a ledger-based wallet, adapter-based biller integrations, a payment
state machine and asynchronous post-payment processing.

This report labels its evidence: tests that were run and passed, results
reported by individual team members, and targets that are not yet
demonstrated. The main open item is the performance target of 100
payments per second, which the recorded load test does not cover
(Section 6.6).

## 1. Project Overview

### 1.1 The payment process

1.  The customer selects a biller and service.
2.  The system retrieves the bill information (inquiry).
3.  The applicable service fee is calculated.
4.  Fraud checks are performed.
5.  The required amount is held in the customer's wallet.
6.  The payment request is sent to the external biller.
7.  The system processes the biller's response.
8.  The wallet is charged only after the biller confirms.
9.  The customer receives a payment notification.

The main engineering challenge is keeping financial operations correct
when external billers are slow, unavailable, or return duplicate or
delayed responses.

### 1.2 Responsibilities and leads

  -----------------------------------------------------------------------
  Name                    Responsibility          Main components
  ----------------------- ----------------------- -----------------------
  Shrouk Essam            Accounts and Wallet     Wallet, ledger,
                                                  top-ups, refunds,
                                                  account operations

  Salma Fathy             Payment Processing and  Payment state machine,
                          Fraud                   idempotency, fraud
                                                  chain, orchestration,
                                                  payment endpoints,
                                                  report assembly

  Salma Ahmed             Biller Catalog and      Biller adapters,
                          Integration             factory, external
                                                  integrations, callbacks

  Sohila Maher            Fees, Notifications,    Fee strategy,
                          Reconciliation and      commission,
                          DevOps                  notifications,
                                                  settlement, CI/CD
  -----------------------------------------------------------------------

Phase 2 leads: Requirements and Product: Shrouk Essam · Quality and
DevOps: Sohila Maher · Architecture: Salma Fathy.

### 1.3 The brief's minimums at a glance

  ----------------------------------------------------------------------------------------------
  Requirement             Evidence                                       Status
  ----------------------- ---------------------------------------------- -----------------------
  At least 6 modules      Accounts and Wallet, Biller Catalog, Payment   Met
                          Processing, Biller Integration, Fees and       
                          Commissions, Notifications, plus Fraud Checks  
                          and Reconciliation                             

  Relational database, at PostgreSQL with EF Core migrations in          Met
  least 10 tables,        `src/PayLink.Api/Migrations`                   
  migrations in the                                                      
  repository                                                             

  At least 20 REST        21 operations documented in the generated      Met
  endpoints documented    OpenAPI document, including 18 operations      
  with OpenAPI            under `/api`                                   

  At least 5 design       State, Chain of Responsibility, Adapter,       Met
  patterns                Factory, Strategy (Section 9.1)                

  3 ADRs and a quality    `docs/adr/ADR-001` to `ADR-003`;               Met
  analysis                `docs/report/quality-attributes-analysis.md`   

  Docker for each         API and mock biller images; compose file with  Met
  component and one       the database                                   
  compose file                                                           

  Pipeline: build, lint,  Section 6.5                                    Met (hosted runner, see
  test, coverage, images;                                                6.5)
  deploy on main with                                                    
  health check and                                                       
  rollback                                                               

  One automated test per  Section 4.5                                    Met
  hard case                                                              

  ElectroCo v2 absorbed   Section 5.3                                    Met
  by changing only the                                                   
  integration                                                            

  Coverage above 70% on   77.4% for the whole API; no separate           Partly
  domain logic            domain-only figure (Section 10)                

  100 payments per second Settings endpoint load test only; payment      Not demonstrated
  for 1 minute            endpoint target not tested (Section 6.6)       
  ----------------------------------------------------------------------------------------------

## 2. Architecture Decision and Quality Attributes

Section owner: Salma Fathy (ADR 1 and quality analysis).

### 2.1 Architecture decision

PayLink is a modular monolith with selected hexagonal principles. It is
one deployable unit with separated business modules: Accounts and
Wallet, Biller Catalog, Payment Processing, Biller Integration, Fees and
Commissions, Fraud Checks, Notifications and Reconciliation. It was
chosen over microservices for simpler deployment, shared infrastructure
and easier development and testing. The decision is recorded in
`docs/adr/ADR-001-architecture-style.md`; module communication and data
ownership are in ADR-002 and ADR-003, each comparing at least two
options.

### 2.2 Architectural boundaries

Selected interfaces reduce direct dependencies between business logic
and external systems: `IBillerPayer` and `IBillerAdapter` (billers),
`IFeeStrategy` (fees), `IPaymentRepository` (persistence) and
`IEventPublisher` (post-payment events). `PaymentOrchestrator` is an
application service: it coordinates the payment flow across module
boundaries and is not a separate service.

### 2.3 Quality attributes

  ---------------------------------------------------------------------------------------------------------
  Attribute         Target in the     Evidence                                            Status
                    brief                                                                 
  ----------------- ----------------- --------------------------------------------------- -----------------
  Correctness       Zero double       Hard cases 1 and 4 (Sections 3.3 and 4.5)           Met
                    charges and zero                                                      
                    negative balances                                                     
                    in the                                                                
                    concurrency and                                                       
                    duplicate tests                                                       

  Performance       100 payments per  Only a settings endpoint was load tested (Section   Not demonstrated
                    second sustained  6.6)                                                
                    for 1 minute                                                          

  Resilience        A biller outage   `One_biller_down_does_not_prevent_other_payments`   Met
                    does not stop                                                         
                    payments to other                                                     
                    billers                                                               

  Modifiability     Adding a biller   Hard case 8 (Section 4.5) and the ElectroCo v2      Met
                    touches only the  change (Section 5.3)                                
                    Biller                                                                
                    Integration                                                           
                    module and                                                            
                    configuration                                                         

  Auditability      Every money       One audit record per ledger transaction             Implemented
                    movement has an                                                       
                    audit record                                                          

  Testability       At least 70% line 77.4% for the whole API (Section 10)                Partly
                    coverage on                                                           
                    domain logic                                                          
  ---------------------------------------------------------------------------------------------------------

**Performance.** Calls to external billers are asynchronous, and a
10-second timeout stops a payment from waiting indefinitely. Daily
payment totals are computed with database queries instead of loading
payment records into memory.

### 2.4 Availability and reliability

Biller-specific communication is isolated in the integration layer. A
timeout or missing response puts the payment in the Unknown state and
keeps the funds held until the final biller result is known. A persisted
re-query process asks the biller again after 1, 5 and 15 minutes. An
Unknown payment is never refunded automatically, because the biller may
have completed the transaction without answering. Post-payment work
(notifications, commission, reconciliation) runs asynchronously (Section
6.3), so a slow notification provider cannot delay a payment.

Known limitation: the re-query scheduler needs a distributed claim
mechanism before it can run safely on several API instances.

## 3. Wallet and Ledger Implementation

Section owner: Shrouk Essam.

### 3.1 Ledger-based balance

The Wallet entity has no stored balance. It holds the wallet ID, the
customer or biller reference, wallet type, currency, version and
creation time. Each money movement is a `LedgerEntry` with the wallet
ID, transaction ID, entry type, balance bucket (Available or Held), a
signed decimal amount, a related payment, top-up or refund reference,
timestamp, actor, description and an optional reversal reference.
`WalletBalanceCalculator` sums the entries into the two buckets, and
`WalletQueryService` uses it for wallet summaries and transaction
history.

### 3.2 Financial operations

  -----------------------------------------------------------------------
  Operation               When                    Ledger entries created
  ----------------------- ----------------------- -----------------------
  Hold                    Before contacting the   Available: negative.
                          biller; the full amount Held: positive
                          including the fee is    
                          reserved                

  Charge                  After the biller        Customer Held: negative
                          confirms                payment total. Biller
                                                  Available: positive
                                                  bill amount. FeeIncome
                                                  Available: positive fee

  Release                 The biller refuses; the Held: negative.
                          amount returns to the   Available: positive
                          customer                

  Top-up                  A successful top-up     Credit in the
                                                  customer's wallet and a
                                                  matching debit in the
                                                  ExternalFunding wallet

  Refund                  A refund of a completed New entries return the
                          payment (the payment    bill amount and fee and
                          stays Completed)        reference the originals
                                                  through
                                                  `ReversesEntryId`

  Agent commission        An eligible             Balanced debit from
                          agent-assisted payment  FeeIncome and credit to
                          completes               the agent wallet
  -----------------------------------------------------------------------

Top-ups use idempotency checks so repeated requests do not create
duplicate movements.

### 3.3 Concurrency protection

Wallet operations use version-based optimistic concurrency: the service
starts a transaction, reads the wallet version, increments it only if
unchanged, performs the operation, saves and commits. If another
operation changed the version, it retries up to five times.

The concurrency test uses a 500 EGP wallet and two simultaneous holds of
352.50 EGP. In each of 20 rounds exactly one hold succeeds and the other
receives `InsufficientFunds`. The final balances are Available 147.50
EGP and Held 352.50 EGP, and the available balance never becomes
negative.

### 3.4 Audit records

`AuditWriter` records hold, charge, release, top-up, refund approval and
rejection, and agent commission, with the action, entity reference,
reason, and old or new values. In the wallet and top-up flows the audit
record is saved together with the ledger changes. The implementation
creates one audit record per ledger transaction or business operation,
which matches the task split ("Audit log: table, writer, one record per
ledger transaction").

### 3.5 Testing

The wallet concurrency test passed against a dedicated PostgreSQL test
database. Coverage figures and their limits are in Section 10.

## 4. Payment Life Cycle and the Eight Hard Cases

Section owner: Salma Fathy.

### 4.1 Payment state machine

The states are Initiated, FundsHeld, SentToBiller, Completed, Rejected,
Failed, Unknown and Refunded. The allowed transitions are:

  From           To             Condition
  -------------- -------------- -----------------------------------------------
  Initiated      FundsHeld      Fraud checks pass and funds are held
  Initiated      Rejected       A fraud check fails or funds are insufficient
  FundsHeld      SentToBiller   The payment request is sent to the biller
  SentToBiller   Completed      The biller confirms success
  SentToBiller   Failed         The biller refuses the payment
  SentToBiller   Unknown        No response within the timeout
  Unknown        Completed      A later response confirms success
  Unknown        Failed         A later response confirms failure
  Failed         Refunded       The held amount is released

Completed, Rejected and Refunded are final. The Refunded payment state
applies only to failed payments whose held funds are released; a refund
approved after a payment completed is a separate refund record with
reversal ledger entries while the payment stays Completed (Section 3.2).
An Unknown payment cannot move directly to Refunded.

All status changes go through `Payment.MoveTo`, which validates the
transition and records the status history. The rules are a transition
table, not one class per state: our states carry no behaviour of their
own, and the table can be compared row by row with the state diagram. If
states later gain their own behaviour, one class per state would be the
next step.

### 4.2 Payment orchestration

`PaymentOrchestrator` runs the use case in this order: resolve the
biller service; calculate the fee; create the payment or return the
original one for a repeated idempotency key; run the fraud checks; hold
the full amount; send the request to the biller (10-second timeout);
process the response; charge or release the wallet; publish the outcome
for notification processing. A confirmation charges the wallet; a
refusal releases the hold and moves the payment through Failed to
Refunded; no response makes the payment Unknown with the hold kept, and
the customer is told the payment is being processed.

### 4.3 Idempotency

The same idempotency key with the same request data returns the original
payment. A request hash detects the same key reused with different data
(a different amount or bill reference), which is refused. The database
also enforces uniqueness on the customer and idempotency key.

### 4.4 Fraud checks

Fraud checks use the Chain of Responsibility pattern, in this order:
blocked account; payment velocity (more than five payments within 60
seconds); individual amount limit (5.00 to 10,000.00 EGP); daily limit
(basic 5,000 EGP, verified 30,000 EGP). The chain stops at the first
rejection, and a rejected payment never reaches the wallet hold. The
limits come from configuration, not from the rule classes.

### 4.5 Results of the eight hard cases

All tests below passed in the full-suite run described in Section 10.

  -----------------------------------------------------------------------------------------------------------------------------------------
  \#             Hard case      Test evidence                                                                Result         Notes
  -------------- -------------- ---------------------------------------------------------------------------- -------------- ---------------
  1              Duplicate      `Same_key_and_same_data_returns_the_original_payment`,                       PASS, 3 tests  Same data
                 payment        `Same_key_with_different_amount_is_refused`,                                                returns the
                 request        `Same_key_with_different_bill_reference_is_refused`                                         original; a
                                                                                                                            changed amount
                                                                                                                            or bill
                                                                                                                            reference is
                                                                                                                            refused

  2              Biller timeout `Timeout_makes_payment_unknown_and_keeps_hold`,                              PASS, 2 tests  Payment becomes
                                `PayAsync_WhenBillerTimesOut_ShouldKeepHoldAndSetUnknown`                                   Unknown; the
                                                                                                                            hold stays;
                                                                                                                            nothing is
                                                                                                                            charged or
                                                                                                                            released; the
                                                                                                                            orchestrator
                                                                                                                            sends the
                                                                                                                            "being
                                                                                                                            processed"
                                                                                                                            notification

  3              Biller refuses `Refused_payment_releases_hold_and_becomes_refunded`                         PASS, 1 test   History
                 the payment                                                                                                FundsHeld →
                                                                                                                            SentToBiller →
                                                                                                                            Failed →
                                                                                                                            Refunded; one
                                                                                                                            hold, one
                                                                                                                            release, no
                                                                                                                            charge, failure
                                                                                                                            notification
                                                                                                                            with the reason

  4              Concurrent     `Two_payments_at_the_same_moment_only_one_can_hold_the_money`,               PASS, 2 tests  20 rounds on
                 wallet         `Insufficient_funds_rejects_payment`                                                        PostgreSQL: one
                 payments                                                                                                   hold succeeds
                                                                                                                            each round; a
                                                                                                                            payment whose
                                                                                                                            hold fails ends
                                                                                                                            Rejected

  5              Notification   `SendWithRetry_WhenAllAttemptsFail_MarksNotificationUndelivered`,            PASS, 2 tests  All attempts
                 delivery       `SendWithRetry_WhenRetrySucceeds_MarksNotificationDelivered`                                fail:
                 failure                                                                                                    Undelivered. A
                                                                                                                            retry succeeds:
                                                                                                                            Delivered. The
                                                                                                                            payment result
                                                                                                                            is unchanged

  6              Duplicate or   `SecondSuccessCallback_IsIgnoredAndLogged`,                                  PASS, 2 tests  A second
                 conflicting    `FailedAfterCompleted_IsAConflict_AndChangesNothing`                                        success is
                 callback                                                                                                   ignored and
                                                                                                                            logged; a
                                                                                                                            failure after
                                                                                                                            completion is a
                                                                                                                            conflict and
                                                                                                                            nothing is
                                                                                                                            released

  7              Settlement     `Compare_WhenFailedPaymentExistsInSettlementFile_ReturnsFailedButSettled`,   PASS, 2 tests  A Failed
                 lists a Failed `ProcessAsync_WhenEntryHasNoMatchingPayment_SavesUnknownEntryDifference`                    payment found
                 payment                                                                                                    in the
                                                                                                                            settlement file
                                                                                                                            is flagged as
                                                                                                                            failed but
                                                                                                                            settled for
                                                                                                                            support review;
                                                                                                                            discrepancies
                                                                                                                            are saved
                                                                                                                            without
                                                                                                                            changing
                                                                                                                            payment states

  8              Adding a new   Four tests in `DummyBillerAdapterTests`                                      PASS, 4 tests  See below
                 biller                                                                                                     
  -----------------------------------------------------------------------------------------------------------------------------------------

**Case 8 -- adding a biller.** A dummy biller `DUMMYBILL` was added in
commit 5134515. `git show --stat` on that commit lists two files:
`src/PayLink.Api/Integrations/DummyBillerAdapter.cs` and
`tests/PayLink.Tests/Integrations/DummyBillerAdapterTests.cs`. Adapters
are discovered by scanning for `IBillerAdapter` implementations, and the
factory picks one by biller code. The four tests cover adapter payment,
inquiry, factory selection and registration. This shows the tested
extension path; it does not prove that every future biller needs no
configuration work.

**Resilience.** The target "a biller outage does not stop payments to
other billers" is covered by
`One_biller_down_does_not_prevent_other_payments` in
`PaymentOrchestratorTests`.

### 4.6 Execution summary

The selected hard-case executions total 18 (3 + 2 + 1 + 2 + 2 + 2 + 2 +
4), with 18 passed and 0 failed. This is not a claim that the whole
suite has only 18 tests (Section 10).

### 4.7 TDD evidence

The commit history shows the failing test first, then the code, then the
cleanup, for these features:

-   **State machine (#30):** 0340f4d (red: failing tests for all 64
    pairs, 9 allowed and 55 forbidden), cb199ee (green), 06b0c9a
    (clean).
-   **Idempotency check (#31):** two red, green and clean cycles: the
    same key and data returns the original payment, and the same key
    with a different amount or bill reference is refused.
-   **Fee calculator (Strategy), agent commission and the settings
    endpoint:** each was redone or written test first with a real
    failing run before the code (prompt-log entries 9, 10 and 12).
-   **Fraud chain:** the chain itself was built with a red, green and
    clean cycle. The individual rules were then written together with
    their tests.
-   Other lanes' TDD issues: wallet balance from ledger entries (#29)
    and biller timeout (#34); their evidence is in their own commit
    histories.

## 5. Biller Catalog and Integration

Section owner: Salma Ahmed.

### 5.1 Adapter-based integration

Each biller has its own protocol, and the payment workflow talks to all
of them through one abstraction (the Adapter pattern). The biller
adapter factory selects the implementation by biller code, which keeps
protocol details out of the payment module.

### 5.2 Supported integrations

  -----------------------------------------------------------------------
  Biller                  Protocol                Notes
  ----------------------- ----------------------- -----------------------
  ElectroCo               REST, JSON              10-second timeout; no
                                                  answer is treated as
                                                  Unknown

  AquaCo                  SOAP-style XML          Inquiry and payment
                                                  responses, error codes,
                                                  overpayment refusal

  TopUpNet                REST, JSON,             Delayed callbacks; a
                          asynchronous            repeated success
                                                  callback is ignored and
                                                  logged; a failure after
                                                  completion is a
                                                  conflict that changes
                                                  nothing
  -----------------------------------------------------------------------

### 5.3 The ElectroCo v2 change

ElectroCo's v2 API changed the request and response field names, moved
amounts from pounds to piasters and required signed requests. These
protocol changes are handled by the ElectroCo integration, keeping
protocol-specific details outside the payment workflow.

The implementation commit (`0917c0e`) changed the following files:

-   `src/PayLink.Api/Integrations/BillerResult.cs`
-   `src/PayLink.Api/Integrations/ElectroCoAdapter.cs`
-   `src/PayLink.Api/Integrations/ElectroCoClient.cs`
-   `src/PayLink.Api/Integrations/IBillerAdapter.cs`
-   `src/PayLink.Api/Program.cs`
-   `src/MockElectroCo/Program.cs`
-   `tests/PayLink.Tests/Integrations/BillerAdapterFactoryTests.cs`
-   `tests/PayLink.Tests/Integrations/ElectroCoClientTests.cs`

The changes were concentrated in the Integration layer, its mock
service, related tests and application registration. No files in the
Payments, Fraud, Accounts, Fees, Notifications or Reconciliation modules
were changed in this implementation commit.

The v2 documentation was subsequently merged in commit `9d9f86f`, which
changed only `docs/report/ElectroCo_v2_integration.md`.

### 5.4 Biller catalog

Administrators can add, edit and disable billers and services, and
customers can list the available billers with the input fields each
service requires. Different biller requirements are therefore data, not
hard-coded branches in the payment flow.

### 5.5 Limitations

Each adapter must correctly translate biller-specific data into the
common payment model. The evidence confirms the selected timeout,
callback and dummy-adapter scenarios; it is not an independent check of
every possible external biller failure.

## 6. Fees, Notifications, Reconciliation and DevOps

Section owner: Sohila Maher.

### 6.1 Fee calculation

The Fees module uses the Strategy pattern.

  Service              Fee
  -------------------- ------------------------------------------
  Electricity, water   2.50 EGP
  Mobile top-up        1.5%, minimum 1 EGP
  Internet             2 EGP up to 200 EGP; 4 EGP above 200 EGP

Fees use two-decimal precision and half-up rounding. A promotion period
can set the fee to zero for a configured biller between its start and
end dates (disabled by default; set through application settings or
environment variables). Administrative settings changes are validated
and audited with the old and new value, actor, time and reason. Known
limitation: the promotion settings are not fully editable through the
admin endpoint.

### 6.2 Agent commission

An eligible completed agent payment generates a commission of 40% of the
service fee, recorded as two balanced ledger entries (debit FeeIncome,
credit the agent wallet) and a commission record with the payment,
agent, rate, amount and ledger entry. Processing is idempotent, so the
same commission is never credited twice. Failed, refunded, unknown or
ineligible payments generate none.

### 6.3 Notifications and events

The project has RabbitMQ configured through Docker Compose, with payment
events published through the event-publishing abstraction. A
`RabbitMqConsumer` receives payment events and passes them to
`PaymentEventProcessor`, which handles agent commissions and triggers
notifications.

These tasks are handled asynchronously so that the payment request does
not have to wait for SMS or push delivery. If notification delivery
fails, it is retried three times with delays of 1, 2 and 4 seconds, then
marked `Undelivered`. Notification failure does not reverse or change a
completed payment.

**Important implementation note:** The repository also documents an
`InProcessEventBus` implementation that uses an in-memory `Channel`. If
this is the implementation registered and used in the current
application configuration, pending events may be lost if the application
restarts. RabbitMQ being configured in Docker Compose does not, by
itself, prove that the application is currently publishing through
RabbitMQ. The active dependency-injection registration determines which
implementation is actually used.

Known limitations: event publishing is fire and forget, so an event can
be lost if publishing fails. An outbox pattern would reduce this risk. A
message rejected after three failed attempts is not requeued.

### 6.4 Settlement and reconciliation

The reconciliation module compares billers' settlement files with
PayLink payments and records differences: entries with no matching
payment, completed payments missing from the file, amount mismatches,
failed or refunded payments appearing as settled, and Unknown payments
with or without settlement results. It records discrepancies without
changing payment or wallet states; Unknown payments stay subject to
support review. Admin endpoints:
`POST /api/admin/reconciliation/files?billerCode=..&date=..`,
`POST /api/admin/reconciliation/files/{id}/run` and
`GET /api/admin/reconciliation/files/{id}`.

### 6.5 CI/CD pipeline

One workflow runs on every push and pull request. The build job
restores, builds in Release, checks formatting with
`dotnet format --verify-no-changes`, runs all tests with coverage
collection against a PostgreSQL 16 service, produces a coverage report
(uploaded as an artifact and added to the job summary), builds the API
image and builds the three mock biller images.

The deploy job runs only on main, and only after the build job succeeds.
It builds the API image, pushes it to GitHub Container Registry tagged
with the commit SHA, starts the `api` service with Docker Compose and
polls `/health` up to 30 times, 2 seconds apart. If the check passes,
the image is also tagged and pushed as `stable`. If it fails, the
rollback step pulls `stable`, recreates the `api` service from it and
checks health again; the job still ends as failed.

Limits: the deploy runs on a GitHub-hosted runner that is discarded
after the job, so it shows the deploy, health-check and rollback
mechanism rather than a persistent environment; it starts the `api`
service and what it depends on, not the mock billers; and no step fails
the build when coverage is below 70%.

### 6.6 Load test

The recorded load test used `scripts/load-test.ps1` against
`GET /api/admin/settings` in Docker Compose, with a target of 100
requests per second for 10 seconds.

  Metric                             Result
  ---------------------------------- ------------------
  Total requests                     1,000
  Elapsed time                       9.43 s
  Throughput printed by the script   106.06 req/s
  Successful / failed                1,000 / 0
  Latency p50 / p95                  2.7 ms / 45.4 ms

The script sends the target number of requests each second and then
waits for all responses, so the printed throughput (requests divided by
elapsed time) mostly reflects its own schedule, not the maximum the
server can handle. The settings endpoint handled the workload without
failures, but the test did not call the payment endpoint, so the brief's
target of 100 payments per second sustained for 1 minute is **not
demonstrated**. A payment test needs a unique idempotency key for every
request and many funded customers, because the velocity rule blocks an
account after 5 payments in 60 seconds.

## 7. API Documentation

The PayLink API is documented using OpenAPI. The application registers
OpenAPI services using `builder.Services.AddOpenApi()` and exposes the
generated document through `app.MapOpenApi()`.

The generated OpenAPI document is available at `/openapi/v1.json`, and a
saved copy is maintained at `docs/openapi.json`.

The generated document contains **21 HTTP operations**, including **18
operations under `/api`**. These operations cover the implemented API
functionality, including:

-   Accounts and Refunds
-   Biller Catalog
-   Admin -- Biller Catalog
-   Admin -- Fees and Limits
-   Payments and Payment Inquiry
-   TopUpNet Callback
-   Notifications
-   Daily Payment Reports
-   Reconciliation
-   Other application endpoints

The Payments operations document their expected status codes:

-   `POST /api/payments/inquiry`: returns 200, 404, 422 or 503.
-   `POST /api/payments`: returns 201 for a new completed payment, 200
    for a repeated key, 202 while the result is pending, 422 when
    rejected or failed, 409 for an idempotency conflict and 503 when the
    service or biller is unavailable.
-   `GET /api/payments/{reference}`: returns the payment with its status
    history, or 404 if it does not exist.

The generated OpenAPI JSON file is included in the project documentation
under `docs/openapi.json`.

## 8. Deployment Comparison

Section owner: Salma Fathy. The local deployment is the API and its
PostgreSQL database in Docker Compose; the mock billers are for testing
only. Prices are AWS list prices for us-east-1, instance cost only,
recorded on 18 December 2026 (sources below).

  -----------------------------------------------------------------------
  Attribute         Local Docker      Virtual machine   Managed
                    Compose                             containers
  ----------------- ----------------- ----------------- -----------------
  Example           Team laptops and  One EC2           ECS on Fargate: 2
                    the build runner  `t3.small`        API tasks of 0.5
                                      running the same  vCPU and 1 GB,
                                      compose file      plus RDS
                                                        PostgreSQL
                                                        `db.t4g.micro`

  Estimated monthly 0 USD cloud cost  About 15 USD      About 48 USD (36
  instance cost                                         for the tasks, 12
                                                        for the database)

  Scaling           Bigger machine    Resize, or add a  Add container
                    only              VM by hand        tasks

  Operational       Local environment OS, backups, TLS, Managed
  responsibility                      server            infrastructure
                                      maintenance       with more
                                                        configuration

  Main risk         One machine, not  We maintain the   Cost grows with
                    reachable by      server; one VM is load; more
                    customers         a single point of components
                                      failure           
  -----------------------------------------------------------------------

The figures exclude storage, load balancer, data transfer and operations
work, and have not been sized against the 100 payments per second
target. Local Docker Compose is enough for development and the
demonstration; a single virtual machine is the cheapest live step;
managed containers become useful when independent scaling is needed.
Before running several API instances, the project needs a claim
mechanism for the re-query scheduler (two instances could process the
same Unknown payment) and controlled database migrations, because
migrations run at startup.

Sources: [Fargate pricing](https://www.vantage.sh/blog/fargate-pricing),
[EC2 t3.small](https://instances.vantage.sh/aws/ec2/t3.small), [RDS
db.t4g.micro](https://www.bytebase.com/dbcost/rds/instance/db.t4g.micro/).
The one-page comparison is `docs/report/deployment-comparison.md`.

## 9. Design Patterns and AI-Assisted Development

### 9.1 Pattern catalogue and repository mapping

  -----------------------------------------------------------------------------------------
  Pattern           Owner             Repository folder or file          Role in PayLink
  ----------------- ----------------- ---------------------------------- ------------------
  State             Salma Fathy       `src/PayLink.Api/Payments/`        Restricts status
                                      (`PaymentStateMachine.cs`)         changes with a
                                                                         transition table
                                                                         and `MoveTo`

  Chain of          Salma Fathy       `src/PayLink.Api/Fraud/`           Runs the fraud
  Responsibility                                                         rules in sequence
                                                                         and stops at the
                                                                         first rejection

  Adapter           Salma Ahmed       `src/PayLink.Api/Integrations/`    Wraps the
                                      (for example                       ElectroCo, AquaCo,
                                      `DummyBillerAdapter.cs`)           TopUpNet and dummy
                                                                         biller protocols

  Factory           Salma Ahmed       `src/PayLink.Api/Integrations/`    Resolves the
                                      (`BillerAdapterRegistration.cs`)   `IBillerAdapter`
                                                                         that matches the
                                                                         biller code

  Strategy          Sohila Maher      `src/PayLink.Api/Fees/`            Separates
                                                                         service-specific
                                                                         fee rules from
                                                                         orchestration
  -----------------------------------------------------------------------------------------

**State and Chain of Responsibility (Salma Fathy).** The state machine
is a transition table with one `MoveTo` method because the states and
transitions are few and fixed, which keeps the rules easy to inspect and
test. The fraud chain keeps each rule separate and lets a new check be
added with one class and one line in the chain builder. Notes:
`docs/report/pattern-notes-state-and-chain.md`.

**Adapter and Factory (Salma Ahmed).** Each concrete adapter handles one
provider's protocol and response mapping.
`BillerAdapterRegistration.AddBillerAdapters()` scans the assembly for
`IBillerAdapter` implementations, and the factory picks the one whose
`BillerCode` matches. A limitation is that each new integration still
needs correct mapping, error handling and tests.

**Strategy (Sohila Maher).** Fee rules are separate per service
category. The code selects them with a `switch`, not a strategy
registry, so a new service type still needs one edit there; a registry
would help if the number of rules grows.

### 9.2 AI-assisted development

The team used AI tools for requirements analysis, implementation,
debugging, testing and documentation. The prompt log
(`docs/prompt-log.md`) contains 19 entries: 7 from the requirements
stage (entries 1 to 7) and 12 from Phase 2 implementation (entries 8 to
19). Across all 19, 15 AI answers were fixed, 2 were rejected and 2 were
accepted. In Phase 2, 10 of the 12 were fixed, 2 were accepted and none
were rejected. Each entry records the prompt, a summary of the answer
and the verdict with its reason.

**Where AI helped.** It drafted the structured prompts and the first
versions of the user stories; it produced the test table for all 64
state pairs and the red, green and clean skeletons; and it helped read
CI failures (formatting errors, an EF Core model mismatch, a NuGet
advisory traced with `dotnet nuget why`).

**Where AI failed and was corrected.** Examples from the log:

-   A generated test file was saved in the wrong folder, so the build
    failed with 27 errors and the red and green commits were made
    without a real test run; the branch was reset and the cycle redone
    (entry 10).
-   A red run failed because Docker was not running, not for the
    expected reason, so it was run again before committing (entry 12).
-   A deploy step started every compose service, including one with an
    empty Dockerfile; it was changed to start only the API and its
    dependencies (entry 13).
-   Newest-version package commands installed EF Core 11 into a net10.0
    project, which failed with NU1202; versions were pinned (entry 17).
-   A folder named Wallet would have clashed with the `Wallet` class
    namespace, so it was renamed Accounts (entry 18).
-   Commands written for the wrong shell, and a `git log --stat` that
    hid a changed file (entries 11 and 16).
-   Two requirements answers were rejected, for example one that
    refunded an unresolved payment automatically when the brief says it
    must wait for reconciliation (entry 3).

Further failures corrected in the payment lane: the first `Payment`
class ignored the team's ER diagram (a global idempotency key, no
reference, no request hash); generated code used the namespace
`PayLink.Payments` while the repository uses `PayLink.Api.Payments`, and
`MoveTo` used strings and `DateTimeOffset` where the entity uses enums
and `DateTime`; a suggested orchestrator duplicated interfaces that
teammates had already built; the first flow created a payment with fee 0
and updated it later, which the `CK_Payments_Total` check would reject;
the `History` list made EF create a shadow column, so the concurrency
test failed in CI with a pending model change; and extra tests proposed
as a TDD cycle would have passed without ever failing, so they were
counted as regression tests, not TDD evidence.

AI suggestions were treated as proposals: the team checked them against
the requirements and against real build and test results.

## 10. Testing, Coverage and Performance Summary

  -----------------------------------------------------------------------
  Area                    Evidence                Result
  ----------------------- ----------------------- -----------------------
  Selected hard-case      18 test executions      18 passed, 0 failed
  tests (Section 4.5)                             

  Full test suite         `dotnet test` on the    passed, 0 failed
                          integrated main at the  
                          submitted commit,       
                          including the           
                          PostgreSQL tests        
                          through Testcontainers  

  Overall API line        CI coverage report      77.4%
  coverage                                        

  Domain-logic coverage   Not measured separately Not available

  Settings endpoint load  1,000 requests offered  All succeeded (Section
  test                    at 100 per second       6.6)

  Payment endpoint load   No result               Not demonstrated
  test                                            
  -----------------------------------------------------------------------

The selected hard-case tests are run with
`dotnet test tests/PayLink.Tests/PayLink.Tests.csproj --filter FullyQualifiedName~<TestClass>`;
they cover the main scenarios and are not a full-suite result.

**Coverage notes.** The 77.4% is the overall `PayLink.Api` figure from
the CI coverage workflow, not a separately calculated domain-logic
percentage, so it does not by itself prove the 70% domain-logic
requirement. Some HTTP endpoint classes and the event consumer classes
have no tests of their own and report 0%, while the logic of
`SettingsService`, `NotificationQueryService`, `ReconciliationService`
and `PaymentEventProcessor` reports 88% to 100%. The workflow publishes
coverage but does not fail the build below 70%.

## 11. Conclusion and Known Limitations

Phase 2 implemented the payment life cycle and the supporting wallet,
integration, fee, notification, reconciliation and deployment
capabilities. The payment workflow handles duplicate requests, failed
biller responses, timeouts and delayed callbacks while protecting wallet
funds, and the selected hard-case tests passed, including the PostgreSQL
wallet concurrency scenario.

Known limitations:

-   No payment load test at 100 payments per second for 1 minute has
    been run (Section 6.6).
-   Coverage is reported for the whole API (77.4%); a separate
    domain-logic figure is not measured and the pipeline has no 70%
    threshold.
-   The transition check alone does not stop two concurrent updates to
    the same payment record.
-   The re-query scheduler needs a distributed claim before several API
    instances can run it.
-   The velocity rule blocks the account from inside the fraud chain, a
    side effect in a chain of otherwise read-only rules.
-   Event publishing is fire and forget, and a message rejected after
    three attempts is not requeued (Section 6.3).
-   Deployment runs on a hosted runner and starts the API service, not
    the mock billers.
-   Promotion settings are not fully editable through the admin
    endpoint.

## References and Project Artifacts

-   Requirements and decisions: `docs/requirements.md`;
    `docs/adr/ADR-001-architecture-style.md`,
    `ADR-002-module-communication.md`, `ADR-003-data-ownership.md`.
-   Design: `docs/design/Payment_Life_Cycle_State_Diagram.plantuml`;
    `docs/design/Sequence_Diagram_Pay_A_Bill.mmd`.
-   API: `docs/openapi.json`.
-   Patterns: `docs/patterns.md`; `docs/patterns/adapter.md`,
    `factory.md`, `strategy.md`;
    `docs/report/pattern-notes-state-and-chain.md`.
-   Analyses and sections: `docs/report/quality-attributes-analysis.md`;
    `docs/report/deployment-comparison.md`;
    `docs/report/section-c-biller-integration.md`;
    `docs/report/section-d-fees-reconciliation-pipeline.md`.
-   Process and tests: `docs/prompt-log.md`; `.github/workflows/` (CI);
    automated tests under `tests/PayLink.Tests/`; load test scripts
    under `scripts/`.
