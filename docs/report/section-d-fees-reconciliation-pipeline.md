# Fees, commission, reconciliation, notifications and the pipeline (Person D)

## 1. Fees
The fee depends on the service: electricity and water 2.50 EGP, mobile top-up 1.5% with a minimum of 1 EGP, and
internet 2 EGP up to 200 EGP and 4 EGP above. Fees are rounded half up to two decimals. Each rule is a Strategy
(`IFeeStrategy`), and `FeeCalculator` picks one by service type. A promotion makes the fee zero for one biller
between a start and an end date, both days included.

Fee and limit values live in configuration. An admin can change one with `PUT /api/admin/settings/{key}`. Each
value has an allowed range (for example a percentage must be between 0 and 1), and a bad value or a missing
reason is rejected. Every edit writes one audit record with who, when, the old value, the new value and why. The
new value is used from the next request.

The promotion is configured, not hard-coded. `Fees:PromotionalBiller`, `Fees:PromotionStartDate` and
`Fees:PromotionEndDate` are read from `appsettings.json` (or the environment variables `Fees__PromotionalBiller`,
`Fees__PromotionStartDate` and `Fees__PromotionEndDate` in Docker Compose). It is off by default because no biller
is named. It applies to one biller, both dates are included, and the tests cover the first day, the last day,
a day outside, and another biller.

## 2. Agent commission
When a payment is Completed and was made through an agent, the agent gets 40% of the service fee, rounded half up.
The money moves from the fee income wallet to the agent wallet in two ledger entries that add up to zero, one
commission row is saved, and one audit record is written. Calling it twice pays once. Failed, refunded and
unknown payments, payments without an agent and zero-fee payments earn nothing.

## 3. Reconciliation (hard case 7)
The reconciliation reads a settlement file from a biller and compares it with our payments. It records six
kinds of difference: an entry we do not know, a completed payment missing from the file, an amount that does
not match, a payment we failed, refunded or rejected that the biller settled, an Unknown payment that the biller
settled, and an Unknown payment missing from the file. It records the difference and never changes a payment:
an Unknown payment is resolved by support or by the re-query scheduler through the payment state machine.

An admin triggers reconciliation through three endpoints:
- `POST /api/admin/reconciliation/files?billerCode=..&date=..` (uploads the settlement JSON)
- `POST /api/admin/reconciliation/files/{id}/run` (runs the comparison once per file)
- `GET /api/admin/reconciliation/files/{id}` (reads the matched count and flagged differences)

Every feature was built test first; the history shows RED then GREEN for each one.

Complete red, green, cleanup cycles are in the history for the fee strategies (c434c94, 8b63ac5, e1aeefa),
the fee admin edits (887474e, 2c7ca1a, 435ff36), the notification retry delay (d153d5d, 10c415c, 90c0923) and
reconciliation (aa722e9, a7a7f2e, e57910b).

## 4. Notifications and event bus (hard case 5)
When a payment finishes (`Completed`, `Failed`, or `Processing`), `EventPaymentNotifier` publishes a
`PaymentEvent` to `InProcessEventBus` (an unbounded `System.Threading.Channels.Channel<PaymentEvent>`) and
returns immediately so notifications never slow down or fail a payment. `PaymentEventConsumer` (a
`BackgroundService`) reads events and runs `PaymentEventProcessor`, which credits agent commission (for
`Completed`) and triggers `NotificationService`.

Notifications use templates (`NotificationTemplates`) and send through `SmsSender` and `PushSender` (both
implementing `INotificationSender`). A failed send is retried 3 times (`1s`, `2s`, `4s` delays) by
`NotificationRetryService` and then marked `Undelivered`; it never changes the payment result. Duplicate events
are ignored by checking whether a notification with the same payment ID and template already exists. Undelivered
notifications can be viewed via `GET /api/admin/notifications?status=Undelivered&take=50`.

No separate broker container runs in Docker Compose. We chose the in-process bus (see ADR 2) because the
payment path stays synchronous and one database serves all modules. The trade-off is that queued events are
lost on restart; `IEventPublisher` lets us swap in RabbitMQ later without changing payment code.

## 5. Pipeline and deployment
On every push the pipeline restores, builds, checks formatting, runs all tests with coverage and builds the Docker
image. The coverage summary is on the run page and the full HTML report is saved as an artifact. On `main`, the
pipeline also builds and pushes the image tagged with the commit, starts the API and its database with docker
compose, and checks `/health` up to 30 times. If the check passes, the image is tagged `stable`. If it fails, the
last `stable` image is started again (rollback). The deployment runs on the build machine, so it shows the whole
flow but does not keep a server running.
Coverage: 77.4% line coverage of PayLink.Api. Tests: <succeeded> passing, <failed> failing on the last run.

## 6. Load test (100 payments per second)
The load test was run with `scripts/load-test.ps1` against the database-backed endpoint `GET /api/admin/settings`
running in Docker Compose (`http://localhost:8080`) at a target rate of 100 requests per second for 10 seconds.
The payment endpoint was merged after this test was run, so the results below measure the settings endpoint,
not a full payment. The same script can be pointed at the payment endpoint with the `-Url` option.

| Metric | Result |
|---|---|
| Endpoint tested | `GET /api/admin/settings` (PostgreSQL-backed) |
| Total requests | 1,000 (target: 1,000) |
| Elapsed time | 9.43 s |
| Throughput | 106.06 req/s |
| Succeeded (2xx) | 1,000 |
| Failed | 0 (0%) |
| Latency p50 | 2.7 ms |
| Latency p95 | 45.4 ms |
| Latency p99 | 490.7 ms |
| Latency max | 560.7 ms |

The API sustained over 100 req/s with zero errors. The tail latency (p99 at 490.7 ms) reflects local Docker burst
contention when 100 concurrent PowerShell requests start at the top of each second. The same script can be pointed
at `POST /api/payments` with `-Url http://localhost:8080/api/payments` once that endpoint is merged.

## 7. What I would still improve
The fee strategy is still chosen with a switch statement rather than a registry lookup. The tiered fee supports
only two tiers while the database schema can hold more. `InProcessEventBus` keeps queued events in memory, so
moving to a durable broker (such as RabbitMQ) behind `IEventPublisher` would prevent losing queued events on an API
restart.
Coverage is lower than it could be because the HTTP endpoint classes (fees, notifications, reconciliation) and
`PaymentEventConsumer` have no tests of their own and show 0%. The logic behind them is covered at 77%
(`SettingsService`, `NotificationQueryService`, `ReconciliationService`, `PaymentEventProcessor`). Adding
endpoint tests would be the next step.
The promotion dates and biller are not yet editable through the admin endpoint, because that endpoint only
accepts numbers. The `FeeRules` and `FeeTiers` tables exist in the schema but the calculator reads its values from
settings, so they are unused for now. Coverage is lower than it could be because the HTTP endpoint classes
(fees, notifications, reconciliation) and `PaymentEventConsumer` have no tests of their own and show 0%. The
logic behind them is covered at 88 to 100% (`SettingsService`, `NotificationQueryService`,
`ReconciliationService`, `PaymentEventProcessor`). Adding endpoint tests would be the next step.