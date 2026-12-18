# Pattern Notes: State and Chain of Responsibility

PayLink Phase 2 · Person B · Task 11

## Where the patterns live in the repository

This is the pattern-to-folder table from the brief (B’s rows).

| Pattern | Owner | Source folder | Files | Tests |
| --- | --- | --- | --- | --- |
| State | B | `src/PayLink.Api/Payments/` | `PaymentState.cs`, `PaymentStateMachine.cs`, `PaymentStatusHistory.cs`, `Payment.cs` (`MoveTo`), `PaymentExceptions.cs` | `tests/PayLink.Tests/Payments/PaymentStateMachineTests.cs` |
| Chain of Responsibility | B | `src/PayLink.Api/Fraud/` | `FraudHandler.cs`, `FraudResult.cs`, `FraudContext.cs`, `FraudSettings.cs`, `BlockedAccountRule.cs`, `VelocityRule.cs`, `SingleAmountRule.cs`, `DailyLimitRule.cs`, `FraudChainBuilder.cs` | `tests/PayLink.Tests/Fraud/FraudChainTests.cs`, `FraudRulesTests.cs` |

---

## Part 1: State (payment life cycle)

### 1.1 Problem

A payment moves through eight states: `Initiated`, `FundsHeld`, `SentToBiller`, `Completed`, `Rejected`, `Failed`, `Unknown` and `Refunded`. Requirement FR-11 (US-11) says a payment may move only through the transitions allowed in section 2.5 of the brief and every other move must be refused, so that each payment is in exactly one valid state and its history can be trusted.

The risks are real money risks, not style risks:

- `Unknown` must never be refunded directly. The money stays held until the system is sure the biller did not receive the payment, so `Unknown` can only become `Completed` or `Failed`, and only `Failed` can become `Refunded`.
- `Completed`, `Rejected` and `Refunded` are final. A late “failed” callback must not change a completed payment (hard case 6).
- Several places change the status: the orchestrator, the re-query scheduler and the TopUpNet callback handler. If each place checked the rules itself, one forgotten check would be enough to refund a payment that the biller actually received.

So the rules must live in one place, be easy to compare with the diagram in section 2.5, and be testable row by row.

### 1.2 Code before

Before the state machine, the `Payment` class held its status as a plain property. Any code could assign a new status directly, and nothing checked that the move was allowed or recorded it:

```csharp
public class Payment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Reference { get; init; }
    public required Guid CustomerId { get; init; }
    public Guid? AgentId { get; init; }
    public required Guid ServiceId { get; init; }
    public decimal BillAmount { get; init; }
    public decimal FeeAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public required string IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }

    // Status could be modified directly without transition validation.
    public PaymentState Status { get; set; } = PaymentState.Initiated;

    public string? FailureReason { get; set; }
    public string? BillerPaymentRef { get; set; }
    public int RequeryCount { get; set; }
    public DateTime? NextRequeryAt { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
```

With this class, `payment.Status = PaymentState.Refunded` was legal from any state, including `Unknown`, and no history row would show that it happened.

### 1.3 AI prompt and answer

**Prompt:** *Review the PayLink payment lifecycle and suggest a centralized state machine implementation in C#. The implementation must enforce the allowed transitions from the project requirements, reject invalid transitions, record payment status history, and ensure Unknown payments cannot be refunded directly.*

**Answer (summary):** *Reconstructed summary, not a verbatim historical answer: The suggested approach was to centralize allowed payment transitions in a state machine, validate every requested transition before changing the payment status, and record each successful transition in the payment history. Unknown payments should only move to Completed or Failed, while only Failed payments can move to Refunded.*

### 1.4 Critique

**Critique of the AI answer.** The reconstructed suggestion describes the required centralized validation, but the original AI response is not available for a direct comparison. We reviewed the final implementation against the project requirements to make sure that `Unknown` cannot move directly to `Refunded`, that `Completed` is final, and that no unsupported payment states were added. The final implementation uses a table-driven state machine rather than separate classes for every state.

**Critique of the final code (what is true today):**

- **It is a table-driven state machine, not the textbook GoF State pattern.** The GoF version has one class per state and each class holds the behaviour for that state. Here the states are an `enum` and the rules are a table of allowed pairs. We chose the table because our states carry no behaviour of their own: what happens on each move (hold funds, call the biller, release the hold, notify) is decided by `PaymentOrchestrator`, and the rules from FR-11 are a list of pairs that can be checked one by one against the state diagram. If the states later gain their own behaviour (for example different time-out rules per state), the next step would be one class per state behind a common interface.
- **Strength: one gate.** Every status change goes through `Payment.MoveTo`, which checks the table, writes a history row and only then changes `Status`. The history table therefore always matches the real path the payment took.
- **Strength: tests cover the whole grid.** `PaymentStateMachineTests` checks all 8 × 8 = 64 pairs: the 9 allowed ones are accepted and the other 55 are refused.
- **Weakness: `Status` has a public setter** (`public PaymentState Status { get; set; }`), so code could still bypass `MoveTo`. It is public because EF Core and the repository need to set it. A stricter version would use a private setter and map it through EF.
- **Weakness: check-then-act is not atomic.** Two callbacks arriving at the same time could both pass `CanTransition` before either saves. The state machine alone does not prevent that; it also needs a concurrency token or a database lock on the payment row.
- **Design point: `Failed` then `Refunded` takes two moves.** When a biller refuses, the orchestrator moves to `Failed`, releases the hold, then moves to `Refunded` with the event `HOLD_RELEASED`. The extra step is deliberate: it is what makes `Unknown` unable to jump to a refund.

### 1.5 Final code

`PaymentState.cs`

```csharp
namespace PayLink.Api.Payments;

public enum PaymentState
{
    Initiated, FundsHeld, SentToBiller, Completed,
    Rejected, Failed, Unknown, Refunded
}
```

`PaymentStateMachine.cs`

```csharp
using static PayLink.Api.Payments.PaymentState;

namespace PayLink.Api.Payments;

public static class PaymentStateMachine
{
    // Allowed transitions from section 2.5 of the brief.
    // Completed, Rejected and Refunded are final: they have no row here.
    private static readonly HashSet<(PaymentState From, PaymentState To)> Allowed = new()
    {
        (Initiated, FundsHeld),
        (Initiated, Rejected),

        (FundsHeld, SentToBiller),

        (SentToBiller, Completed),
        (SentToBiller, Failed),
        (SentToBiller, Unknown),

        // Unknown is never refunded directly: it must become Failed first.
        (Unknown, Completed),
        (Unknown, Failed),

        (Failed, Refunded)
    };

    public static bool CanTransition(PaymentState from, PaymentState to)
        => Allowed.Contains((from, to));
}
```

`Payment.MoveTo` (the single gate for every status change)

```csharp
public void MoveTo(PaymentState newState, string eventName, string? detail, DateTimeOffset now)
{
    if (!PaymentStateMachine.CanTransition(Status, newState))
        throw new InvalidStateTransitionException(Status, newState);

    History.Add(new PaymentStatusHistory
    {
        PaymentId = Id,
        FromStatus = Status,
        ToStatus = newState,
        Event = eventName,
        Detail = detail,
        CreatedAt = now.UtcDateTime
    });

    Status = newState;
    UpdatedAt = now.UtcDateTime;
}
```

The test that covers every row and every forbidden move:

```csharp
[Theory, MemberData(nameof(Allowed))]
public void Allowed_transition_is_accepted(PaymentState from, PaymentState to)
    => Assert.True(PaymentStateMachine.CanTransition(from, to));

[Theory, MemberData(nameof(Forbidden))]
public void Forbidden_transition_is_refused(PaymentState from, PaymentState to)
    => Assert.False(PaymentStateMachine.CanTransition(from, to));
```

`Forbidden` is built from every (from, to) pair of the enum minus the allowed list, so a new state added later is automatically tested as forbidden everywhere until a row is added on purpose.

---

## Part 2: Chain of Responsibility (fraud checks)

### 2.1 Problem

Before a payment can hold any money, it must pass four checks, in this order:

| Order | Rule | Requirement | Rejection reason |
| --- | --- | --- | --- |
| 1 | Blocked account | FR-19 and FR-21 (blocks set by the velocity rule or by support) | `Account blocked` |
| 2 | Velocity: more than 5 payments in 60 seconds | FR-19 | `Too many payments, account blocked for 10 minutes` |
| 3 | Single payment range: 5.00 to 10,000.00 EGP | FR-18 | `Amount below the 5.00 minimum` / `Amount above the 10,000.00 maximum` |
| 4 | Daily limit: 5,000 basic, 30,000 verified | FR-18 | `Daily limit exceeded` |

The first failing rule rejects the payment with its own reason and the later rules are not run. The requirements also say these values can change without redeploying (FR-24), and we expect to add rules over time. Written as one method with four `if` blocks, every new rule means editing and re-testing the same method, and a rule cannot be tested without all the others.

### 2.2 Code before

The history we have for this chain shows its base class, `FraudHandler`, before and after the cleanup commit. The cleanup replaced a compact null-conditional expression with an explicit conditional.

Before:

```csharp
public FraudResult Handle(FraudContext context)
{
    var result = Check(context);

    if (!result.Passed)
        return result;

    return _next?.Handle(context) ?? FraudResult.Pass();
}
```

After:

```csharp
public FraudResult Handle(FraudContext context)
{
    var result = Check(context);

    if (!result.Passed)
        return result;

    return _next is null ? FraudResult.Pass() : _next.Handle(context);
}
```

A single-method version of the fraud checks is not part of our history, so the alternative we rejected is described, not quoted: one method with four `if` blocks, one per rule, in the order of the table above. It would work, but every new rule would mean editing and re-testing that one method (see 2.1).

### 2.3 AI prompt and answer

**Prompt:** *Review the PayLink fraud-check requirements and suggest a Chain of Responsibility implementation in C#. Each fraud rule should be independent, execute in a defined order, and stop processing when a rule rejects a payment. Fraud thresholds should be configurable through FraudSettings rather than hard-coded inside the rules.*

**Answer (summary):** *Reconstructed summary, not a verbatim historical answer: The suggested approach was to create a common FraudHandler abstraction and implement each fraud check as a separate handler. The handlers should be linked in the required order, pass the FraudContext between rules, and stop when a rule returns a rejection. Configuration values should be supplied through FraudSettings.*

### 2.4 Critique

**Critique of the AI answer.** The reconstructed suggestion describes the general Chain of Responsibility structure, but the original AI answer is not available for direct evaluation. We reviewed the final implementation against the requirements to verify the order of the four rules, the first-rejection behaviour and the configurable thresholds. The code review also identified that `VelocityRule` has a database-related side effect through `IAccountBlocker.Block`, and that only the first rejection reason is returned.

**Critique of the final code (what is true today):**

- **Strength: adding a rule is two small steps.** Write a class that inherits `FraudHandler` and add one line to `FraudChainBuilder.Build`. No existing rule changes, which is the modifiability argument for the architecture analysis.
- **Strength: rules are tested alone and together.** `FraudRulesTests` tests each rule with boundary values (4.99 / 5.00, 10,000.00 / 10,000.01, exactly 5,000 allowed). `FraudChainTests` uses a stub rule to prove that the chain passes when all rules pass and stops at the first rejection without calling the next rule.
- **Strength: rules are pure.** Each rule only reads a `FraudContext` that is built once by `FraudContextProvider`, so a rule needs no database in its test.
- **Weakness: `VelocityRule` has a side effect.** It calls `IAccountBlocker.Block` inside `Check`, so it changes the database while the other rules only read. The test with a fake blocker proves it blocks once for 10 minutes, and the chain test proves a blocked account is rejected *before* velocity runs, so it is not blocked twice. A cleaner design would return a “block this account” result and let the orchestrator do the blocking.
- **Weakness: the context is built before any rule runs.** The provider reads the user, today’s total and the last-minute count even when rule 1 would reject at once. We accepted this for pure, easy-to-test rules.
- **Weakness: only the first reason is returned.** If a payment breaks two rules the customer sees only the first one.
- **Order matters and is fixed in one place.** Blocked and velocity come first because they depend on the account, not on this payment’s amount.

### 2.5 Final code

`FraudHandler.cs` (the abstract link)

```csharp
namespace PayLink.Api.Fraud;

public abstract class FraudHandler
{
    private FraudHandler? _next;

    // Links the next rule and returns it, so links can be chained.
    public FraudHandler SetNext(FraudHandler next)
    {
        _next = next;
        return next;
    }

    public FraudResult Handle(FraudContext context)
    {
        var result = Check(context);

        if (!result.Passed)
            return result;

        return _next is null ? FraudResult.Pass() : _next.Handle(context);
    }

    // The rule itself: pass, or reject with a reason.
    protected abstract FraudResult Check(FraudContext context);
}
```

`FraudResult.cs`

```csharp
public record FraudResult(bool Passed, string? Reason = null)
{
    public static FraudResult Pass() => new(true);
    public static FraudResult Reject(string reason) => new(false, reason);
}
```

Two of the four rules (the others follow the same shape):

```csharp
public class BlockedAccountRule : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
        => context.IsBlocked ? FraudResult.Reject("Account blocked") : FraudResult.Pass();
}

public class DailyLimitRule(FraudSettings settings) : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
    {
        var limit = context.IsVerified ? settings.DailyLimitVerified : settings.DailyLimitBasic;

        return context.TodayTotal + context.BillAmount > limit
            ? FraudResult.Reject("Daily limit exceeded")
            : FraudResult.Pass();
    }
}
```

`FraudChainBuilder.cs` (the only place that knows the order)

```csharp
public static class FraudChainBuilder
{
    public static FraudHandler Build(FraudSettings settings, IAccountBlocker blocker)
    {
        var first = new BlockedAccountRule();
        first.SetNext(new VelocityRule(settings, blocker))
             .SetNext(new SingleAmountRule(settings))
             .SetNext(new DailyLimitRule(settings));
        return first;
    }
}
```

How the orchestrator uses it (one call, no knowledge of the individual rules):

```csharp
var fraud = fraudChain.Handle(fraudContext);

if (!fraud.Passed)
    return Reject(payment, "FRAUD_REJECTED", fraud.Reason!);
```

The limits come from `FraudSettings` (minimum 5, maximum 10,000, daily 5,000 basic and 30,000 verified, 5 payments per 60 seconds, 10 minute block), so changing a value changes no rule class.
