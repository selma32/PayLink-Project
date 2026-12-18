# Wallet, ledger and database foundation (Person A)

*Items in [square brackets] must be confirmed or filled in before this goes into the report.*

## 1. What I built

I own the database and the money code. The ER diagram has 22 tables. I built them in five groups, each as its own pull request with its own migration:

| Group | Tables |
|---|---|
| Accounts | users, wallets, ledger_entries, topups |
| Catalog and configuration | billers, biller_services, service_input_fields, fee_rules, fee_tiers, system_settings |
| Payments | payments, payment_inputs, payment_status_history, commissions |
| Requests and messages | biller_interactions, notifications, refund_requests, verification_requests |
| Reconciliation and audit | settlement_files, settlement_entries, reconciliation_differences, audit_logs |

On top of the tables I wrote: the wallet balance calculator (TDD), the wallet service (hold, charge, release), [top-up, balance and history endpoints, upgrade to Verified, block and unblock, the account blocker for B's velocity rule: keep only what is merged].

## 2. Ledger design

**There is no balance column.** A wallet's balance is the sum of its ledger entries (FR-5), counted separately for the Available and Held buckets. `WalletBalanceCalculator` does the sum. Because nothing stores a balance, no code path can overwrite it.

**Every money movement is a group of entries that add up to zero**, tied together by one `TransactionId`:

| Movement | Entries |
|---|---|
| Top-up | customer Available +X, external-funding wallet -X (2) |
| Hold | customer Available -X, customer Held +X (2) |
| Charge | customer Held -total, biller wallet +bill amount, fee-income wallet +fee (3) |
| Release | customer Held -X, customer Available +X (2) |

PayLink's own money (fee income, external funding, one payable wallet per biller) lives in system wallets, so the ledger always balances. Corrections are new entries that point to the entry they reverse. An entry is never edited.

## 3. Rules enforced by the database, not only by code

| Rule | How it is enforced |
|---|---|
| Exact money | every money column is `numeric(12,2)` (`decimal` in C#), never floating point |
| The same payment cannot be saved twice (hard case 1) | unique index on `(CustomerId, IdempotencyKey)`, so even two requests at the same instant cannot both succeed |
| One wallet of each type per user, and the owner rules | filtered unique indexes and the check constraint `CK_Wallets_Owner` (customer and agent wallets need a user, biller wallets need a biller, system wallets need neither) |
| The total is always bill plus fee | check constraint `CK_Payments_Total` |
| At most one open or approved refund per payment | filtered unique index on `RefundRequests.PaymentId` |
| A reviewed request names its reviewer | check constraints on `RefundRequests` and `VerificationRequests` |
| Every audit record answers "why" | check constraint `CK_AuditLogs_Reason` |
| [Audit rows cannot be changed] | [database trigger `trg_audit_logs_append_only`: include only if this step was done] |
| Money records are never deleted by accident | `DeleteBehavior.Restrict` on every money table |

Statuses are stored as text (`FundsHeld`), so they match the state diagram and are readable in the database.

## 4. Migrations

There are [N] migrations, all in the repository. My routine, after two mistakes (section 8): change the code, build, create the migration, read its `Up` method, apply it. Only I create migrations, so the team never has competing ones.

## 5. Wallet service (hold, charge, release)

`WalletService` implements the `IWalletService` contract that B's payment flow calls. Each operation:

1. runs in **one database transaction**, so the ledger entries and the audit record are saved together or not at all;
2. first **locks the wallet** by raising `Wallets.Version` with a conditional update (`WHERE Version = old`). If another operation got there first, it reads the new state and tries again;
3. is **safe to repeat**: it checks whether a ledger entry of that type already exists for the payment, and does nothing if it does;
4. refuses impossible combinations: a charged payment cannot be released, and a released payment cannot be charged;
5. writes **one audit record per ledger transaction** (FR-25).

## 6. Test evidence

**TDD (wallet balance, issue #29).** The history reads, oldest first: red, green, red, green, red, green, red, green, clean:

```
test:     failing test for empty wallet balance (red)
feat:     empty wallet has a zero balance (green)
test:     failing test for a 500 top-up (red)
feat:     sum ledger amounts into the available balance (green)
test:     failing test for a hold moving money to held (red)
feat:     compute available and held balances separately (green)
test:     failing test for entries of another wallet (red)
feat:     ignore ledger entries of other wallets (green)
refactor: extract SumOf to remove duplication (clean)
```

The four behaviours are: an empty wallet is zero, a top-up adds to Available, a hold moves money from Available to Held, and entries of another wallet are ignored.

**Hard case 4 (two payments, one balance).** An integration test against a real PostgreSQL. It starts two holds of 352.50 EGP on a wallet with 500 EGP at the same moment, with two separate database contexts released together, and repeats this for 20 rounds on fresh data. In every round exactly one hold succeeds and the other gets `InsufficientFunds`, the balance ends at Available 147.50 and Held 352.50, and Available never goes negative. [Result in the pipeline: passed / state the real result.] The test needs a real database because the protection is the database transaction and the `Version` lock; a fake database would pass without proving anything.

**Other tests.** Integration tests against the real database cover [top-up (idempotency, minimum, daily limit, declined card), balance and history, verification requests, block and unblock, the account blocker: keep only what exists]. The integration tests share one test collection so they never rebuild the test database at the same time.

## 7. Coverage

The pipeline reports [X]% line coverage on domain logic [ask D for the number and the report link]. [Generated migration files are excluded from the measurement, because they are generated code, not logic: confirm this is what D configured.]

## 8. Limitations and decisions

- **Login is simulated.** There is no real authentication. Endpoints take the caller from an `X-User-Id` header. This is enough to show the access rules (a customer cannot read another customer's wallet), but it is not secure.
- **Verification result message.** US-2 asks to message the customer when a request is rejected. The reason is stored on the request and the customer reads it from an endpoint; it is not sent through the notification module, because there is no template for it.
- **Not done:** [refund request of a completed payment (task 12, a Could); the ledger duplicate-charge index; anything else not merged: list honestly].
- **Two kinds of block.** Support blocking changes `Status`; B's velocity rule sets `BlockedUntil`. Unblocking changes only `Status`, because US-21 says "provided no other restriction applies".

## 9. Lessons about AI (my lane)

My prompt log has [7] new entries, and in all [7] the first AI answer needed a fix. The most useful ones:

- **Package versions:** the AI installed the newest EF Core packages, which target .NET 11. The build failed on our .NET 10 project until I pinned version 10.0.0.
- **A wrong diagnosis:** the AI guessed a migration was empty. Reading the real file showed it was not, and applying both migrations would have failed on every teammate's computer. I fixed the duplicate before pushing.
- **Operating-system commands:** commands written for one shell did not work in PowerShell.
- **Process:** I now read the `Up` method of every migration before I commit it. The AI helps me write code, but the file in front of me is the truth.

Where it helped: it explained each EF Core idea with examples, wrote the first version of the wallet service and the tests, and reviewed teammates' code. Every part still had to be run, read and corrected by me before it was merged.
