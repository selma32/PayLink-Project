# ADR 3: Who owns which data

Status: Accepted

## Context
All modules store their data in one PostgreSQL database through one `AppDbContext`. Without a rule,
any module could read or change any table, and money rules could be bypassed.

## Decision
Each table has exactly one owning module. Only the owner writes to it. Other modules ask the owner
through its interface, or read through the owner's query service.

| Module | Tables it owns |
|---|---|
| Accounts | users, wallets, ledger entries, top-ups, verification and refund requests |
| Billers | billers, services, service input fields |
| Payments | payments, payment inputs, payment status history |
| Fees | fee rules, fee tiers, system settings, commissions |
| Integrations | biller interactions |
| Notifications | notifications |
| Reconciliation | settlement files, settlement entries, reconciliation differences |
| Shared (Data) | audit log, written through `AuditWriter` by whoever changes money or settings |

Rules that protect the money:
- The wallet balance is never stored. It is the sum of ledger entries, which are only ever added, never
  edited or deleted. A mistake is fixed by adding a reversing entry.
- Every ledger transaction adds up to zero across its entries.
- A wallet operation locks the wallet by bumping its version, so two payments cannot spend one balance.
- Every change of money, fees or limits writes one audit record with who, when, the old and new value, and why.
- Reconciliation only reads payments. It records differences in its own tables and never changes a payment.

## Consequences
- Good: it is clear who to ask and who to blame for each table, and each owner can change its tables freely.
- Cost: the boundary is a convention, not enforced by the database, because the DbContext is shared.
  Code review (the review rotation) is what keeps it true.
- If a module is ever split into its own service, its tables already belong to it.