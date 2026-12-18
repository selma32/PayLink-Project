# Fees, commission, reconciliation and the pipeline (Person D)

## 1. Fees
The fee depends on the service: electricity and water 2.50 EGP, mobile top-up 1.5% with a minimum of 1 EGP, and
internet 2 EGP up to 200 EGP and 4 EGP above. Fees are rounded half up to two decimals. Each rule is a Strategy
(`IFeeStrategy`), and `FeeCalculator` picks one by service type. A promotion makes the fee zero for one biller
between a start and an end date, both days included.

Fee and limit values live in configuration. An admin can change one with `PUT /api/admin/settings/{key}`. Each
value has an allowed range (for example a percentage must be between 0 and 1), and a bad value or a missing
reason is rejected. Every edit writes one audit record with who, when, the old value, the new value and why. The
new value is used from the next request.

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
 Every feature was built test first; the history shows RED then GREEN for each one.
[TO FILL: how it is started (endpoint or job) once it is connected]

## 4. Notifications
A failed notification is retried 3 times and then marked Undelivered, and it never changes the payment result
(hard case 5). [TO FILL: SMS and push senders and the event bus, once built]

## 5. Pipeline and deployment
On every push the pipeline restores, builds, checks formatting, runs all tests with coverage and builds the Docker
image. The coverage summary is on the run page and the full HTML report is saved as an artifact. On `main`, the
pipeline also builds and pushes the image tagged with the commit, starts the API and its database with docker
compose, and checks `/health` up to 30 times. If the check passes, the image is tagged `stable`. If it fails, the
last `stable` image is started again (rollback). The deployment runs on the build machine, so it shows the whole
flow but does not keep a server running.
Coverage: 89.7% Tests: 53 passing on the last run.

## 6. Load test (100 payments per second)
[TO FILL: method and results. Not done yet.]

## 7. What I would still improve
The strategy is still chosen with a switch. The reconciliation needs a trigger. The tiered fee supports only two
tiers while the database can hold more.