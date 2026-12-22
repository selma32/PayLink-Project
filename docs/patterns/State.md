# State Pattern

**Pattern:** State (Table-Driven State Machine)  
**Owner:** Salma Fathy  
**Location:** `src/PayLink.Api/Payments/`  
**Main files:** `PaymentState.cs`, `PaymentStateMachine.cs`, `Payment.cs` (`MoveTo`)

## Problem

A payment moves through eight states: `Initiated`, `FundsHeld`, `SentToBiller`, `Completed`, `Rejected`, `Failed`, `Unknown`, and `Refunded`.

PayLink must enforce specific transition rules. For example, an `Unknown` payment must never be refunded directly because the biller might have processed it successfully. It must first become `Failed`, and only then can it become `Refunded`.

Without centralized transition validation, different components such as `PaymentOrchestrator`, the re-query scheduler, and callback handlers could implement different rules or accidentally allow invalid transitions.

## Code before

The `Payment` class originally exposed its status as a normal public property:

```csharp
public PaymentState Status { get; set; } = PaymentState.Initiated;
```

Any component could change the status directly:

```csharp
payment.Status = PaymentState.Refunded;
```

This allowed invalid transitions and did not automatically record the status change in payment history.

## AI prompt and answer

**Prompt (reconstructed):**

"Implement a centralized state machine for PayLink payments. Enforce the allowed transitions, reject invalid transitions, record payment status history, and ensure Unknown payments cannot be refunded directly."

**Summary of answer:**

Use a centralized `PaymentStateMachine` to define allowed transitions. Every status change should go through `Payment.MoveTo`, which validates the transition and records it in the payment history.

## Critique

**What worked well:**
- All allowed transitions are centralized in `PaymentStateMachine`.
- `Payment.MoveTo` provides a single gate for changing payment status.
- Every successful transition creates a `PaymentStatusHistory` record.
- `Completed`, `Rejected`, and `Refunded` are final states.
- `Unknown` can only transition to `Completed` or `Failed`.
- Tests cover all 64 possible state combinations: 9 allowed and 55 forbidden.
- The table-driven approach makes the transition rules easy to compare with the project requirements.

**Limitations:**
- This is a table-driven state machine, not the textbook GoF State implementation with a separate class for every state.
- `Payment.Status` still has a public setter, which means code can bypass `MoveTo`.
- The state machine does not handle concurrent updates atomically. Database locking or concurrency control is still needed.
- The state machine validates transitions but does not execute business actions such as holding funds or calling the biller. Those responsibilities remain in `PaymentOrchestrator`.

## Final code

### PaymentState.cs

```csharp
namespace PayLink.Api.Payments;

public enum PaymentState
{
    Initiated,
    FundsHeld,
    SentToBiller,
    Completed,
    Rejected,
    Failed,
    Unknown,
    Refunded
}
```

### PaymentStateMachine.cs

```csharp
using static PayLink.Api.Payments.PaymentState;

namespace PayLink.Api.Payments;

public static class PaymentStateMachine
{
    private static readonly HashSet<(PaymentState From, PaymentState To)> Allowed = new()
    {
        (Initiated, FundsHeld),
        (Initiated, Rejected),

        (FundsHeld, SentToBiller),

        (SentToBiller, Completed),
        (SentToBiller, Failed),
        (SentToBiller, Unknown),

        (Unknown, Completed),
        (Unknown, Failed),

        (Failed, Refunded)
    };

    public static bool CanTransition(PaymentState from, PaymentState to)
        => Allowed.Contains((from, to));
}
```

### Payment.MoveTo

```csharp
public void MoveTo(
    PaymentState newState,
    string eventName,
    string? detail,
    DateTimeOffset now)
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

## One note

The State approach protects the payment lifecycle by ensuring that every valid transition follows the business rules. It is especially important in PayLink because an incorrect state transition could cause financial inconsistencies, such as refunding a payment that the biller actually completed.

