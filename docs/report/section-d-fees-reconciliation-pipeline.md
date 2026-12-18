# Fees, commission, reconciliation, notifications and the pipeline (Person D)

## 1. Fees

The fee depends on the service: electricity and water 2.50 EGP, mobile top-up 1.5% with a minimum of 1 EGP, and internet 2 EGP up to 200 EGP and 4 EGP above. Fees are rounded half up to two decimals. Each rule is a Strategy (`IFeeStrategy`), and `FeeCalculator` picks one by service type. A promotion makes the fee zero for one biller between a start and an end date, both days included.

Fee and limit values live in configuration. An admin can change one with `PUT /api/admin/settings/{key}`. Each value has an allowed range, and a bad value or a missing reason is rejected. Every edit writes one audit record with who, when, the old value, the new value and why. The new value is used from the next request.

The promotion is configured, not hard-coded. `Fees:PromotionalBiller`, `Fees:PromotionStartDate` and `Fees:PromotionEndDate` are read from configuration. It applies to one biller, both dates are included, and the tests cover the first day, the last day, a day outside, and another biller.

## 2. Agent commission

When a payment is Completed and was made through an agent, the agent gets 40% of the service fee, rounded half up. The money moves from the fee income wallet to the agent wallet in two ledger entries that add up to zero, one commission row is saved, and one audit record is written. Calling it twice pays once. Failed, refunded and unknown payments, payments without an agent and zero-fee payments earn nothing.

## 3. Reconciliation (hard case 7)

The reconciliation reads a settlement file from a biller and compares it with our payments. It records differences such as unknown entries, completed payments missing from the file, amount mismatches, and payments with failed, refunded, rejected or unknown statuses that the biller settled. It records the difference and never changes a payment.

An admin triggers reconciliation through three endpoints:

- `POST /api/admin/reconciliation/files?billerCode=..&date=..` (uploads the settlement JSON)
- `POST /api/admin/reconciliation/files/{id}/run` (runs the comparison)
- `GET /api/admin/reconciliation/files/{id}` (reads the matched count and flagged differences)

The reconciliation processing is triggered asynchronously through RabbitMQ when configured. The admin run endpoint is also available.

## 4. Notifications and event bus (hard case 5)

When a payment finishes (`Completed`, `Failed`, or `Processing`), `EventPaymentNotifier` publishes a `PaymentEvent` through `IEventPublisher`. In Docker Compose, the configured implementation is `RabbitMqPublisher`, which publishes persistent messages to the durable payment-events queue. Reconciliation requests are published to a separate durable queue.

`RabbitMqConsumer`, a `BackgroundService`, consumes payment events and delegates processing to `PaymentEventProcessor`. The processor credits agent commission for completed payments and triggers `NotificationService`.

Notifications use templates (`NotificationTemplates`) and send through `SmsSender` and `PushSender`, both implementing `INotificationSender`. A failed notification send is retried three times with delays of 1, 2 and 4 seconds, then marked `Undelivered`. Notification failures never change the payment result. Duplicate notifications are prevented by checking whether a notification with the same payment ID and template already exists.

The RabbitMQ publisher and consumer are configured through Docker Compose. The `IEventPublisher` abstraction keeps the payment code independent of the messaging transport. Publishing is fire-and-forget, and broker errors are logged rather than allowed to fail a completed payment. Messages that fail all three consumer attempts are rejected without automatic requeue.

Undelivered notifications can be viewed via `GET /api/admin/notifications?status=Undelivered&take=50`.

## 5. Pipeline and deployment

On every push and pull request, the pipeline restores, builds, checks formatting, runs all tests with coverage and builds the Docker image. The coverage summary is available on the workflow run page and the full HTML report is saved as an artifact.

On `main`, the pipeline also builds and pushes the image tagged with the commit, starts the API using Docker Compose, and checks `/health` up to 30 times. If the health check passes, the image is tagged `stable`. If it fails, the last stable image is started again as a rollback. The deployment runs on the build machine, so it demonstrates the deployment flow but does not provide a permanently running production server.

The latest local test run passed all 340 tests with zero failures.

## 6. Load test (target: 100 requests per second)

The load test was run using `scripts/load-test.ps1` against the database-backed endpoint `GET /api/admin/settings` running in Docker Compose (`http://localhost:8080`). The target rate was 100 requests per second for 10 seconds.

| Metric | Result |
|---|---|
| Endpoint tested | `GET /api/admin/settings` |
| Total requests | 1,000 (target: 1,000) |
| Elapsed time | 9.35 s |
| Throughput | 106.96 req/s |
| Succeeded (2xx) | 1,000 |
| Failed | 0 (0%) |
| Latency p50 | 10.7 ms |
| Latency p95 | 26.8 ms |
| Latency p99 | 60 ms |
| Latency max | 87.7 ms |

The API sustained more than 100 requests per second with zero errors in this test. This test measured the settings endpoint, not the payment endpoint (`POST /api/payments`). Therefore, these results demonstrate the target throughput for the tested endpoint only and do not establish that the full payment flow supports 100 payments per second.

## 7. What I would still improve

The fee strategy is still chosen with a switch statement rather than a registry lookup. The tiered fee supports only two tiers while the database schema can hold more.

RabbitMQ provides asynchronous messaging, but publishing is fire-and-forget. An outbox pattern would improve reliability by ensuring events are not lost if publishing fails. Messages rejected after all consumer attempts would also benefit from a dead-letter queue.

The HTTP endpoint classes and `PaymentEventConsumer` could have additional direct tests to improve coverage. The current test suite passed 340 tests, but a passing test count does not by itself indicate code coverage.

The promotion dates and biller are not yet editable through the admin endpoint, because that endpoint only accepts numeric settings. The `FeeRules` and `FeeTiers` tables exist in the schema but the calculator currently reads its values from settings.