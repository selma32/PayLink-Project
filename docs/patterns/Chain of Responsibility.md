# Chain of Responsibility Pattern

**Pattern:** Chain of Responsibility  
**Owner:** Salma Fathy  
**Location:** `src/PayLink.Api/Fraud/`  
**Main files:** `FraudHandler.cs`, `FraudChainBuilder.cs`, `BlockedAccountRule.cs`, `VelocityRule.cs`, `SingleAmountRule.cs`, `DailyLimitRule.cs`

## Problem

Before a payment can hold any money, it must pass four fraud checks in a specific order:

1. **Blocked Account:** Reject accounts that are already blocked.
2. **Velocity:** Reject accounts exceeding 5 payments within 60 seconds and block them for 10 minutes.
3. **Single Amount:** Ensure the payment is between 5 and 10,000 EGP.
4. **Daily Limit:** Ensure the customer does not exceed 5,000 EGP for basic accounts or 30,000 EGP for verified accounts.

Without a centralized chain, all these checks could be implemented inside one large method or duplicated across different components.

This would make the fraud logic harder to maintain, extend, and test independently.

## Code before

The following is a simplified illustration of the alternative we wanted to avoid, not a verified copy of the original historical implementation:

```csharp
if (isBlocked)
    return Reject("Account blocked");

if (paymentsInLastMinute > 5)
    return Reject("Too many payments");

if (amount < 5 || amount > 10000)
    return Reject("Invalid amount");

if (todayTotal + amount > dailyLimit)
    return Reject("Daily limit exceeded");
```

Every new fraud rule would require modifying the same method.

## AI prompt and answer

**Prompt (reconstructed):**

"Implement a Chain of Responsibility pattern for PayLink fraud checks. Each rule should be independent, execute in a defined order, stop processing when a rule rejects a payment, and use FraudSettings for configurable thresholds."

**Summary of answer:**

Create an abstract `FraudHandler` class that contains a reference to the next handler. Each fraud rule inherits from it and implements its own `Check` method.

The handlers are linked in the required order through `FraudChainBuilder`. If a rule rejects the payment, the chain stops immediately and returns the rejection reason.

## Critique

**What worked well:**
- Each fraud rule has a separate class and responsibility.
- The execution order is centralized in `FraudChainBuilder`.
- A failed rule stops the chain, preventing unnecessary checks.
- New rules can be added by creating another handler and registering it in the builder.
- `FraudSettings` keeps thresholds configurable instead of hard-coded inside the rules.
- Individual rules are tested independently through `FraudRulesTests`.
- `FraudChainTests` verifies that processing stops at the first rejection.
- `PaymentOrchestrator` only needs to call the chain instead of knowing every individual rule.

**Limitations:**
- `VelocityRule` has a side effect because it calls `IAccountBlocker.Block` inside its `Check` method.
- `FraudContext` is built before the chain starts, so database information may be retrieved even when the first rule rejects the account.
- Only the first rejection reason is returned, even if multiple rules would fail.
- The execution order is explicitly defined in the builder, so changing the order requires modifying it.

## Final code

### FraudHandler.cs

```csharp
namespace PayLink.Api.Fraud;

public abstract class FraudHandler
{
    private FraudHandler? _next;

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

        return _next is null
            ? FraudResult.Pass()
            : _next.Handle(context);
    }

    protected abstract FraudResult Check(FraudContext context);
}
```

### FraudResult.cs

```csharp
public record FraudResult(bool Passed, string? Reason = null)
{
    public static FraudResult Pass() => new(true);

    public static FraudResult Reject(string reason) => new(false, reason);
}
```

### Example rule: BlockedAccountRule.cs

```csharp
public class BlockedAccountRule : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
        => context.IsBlocked
            ? FraudResult.Reject("Account blocked")
            : FraudResult.Pass();
}
```

### Example rule: DailyLimitRule.cs

```csharp
public class DailyLimitRule(FraudSettings settings) : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
    {
        var limit = context.IsVerified
            ? settings.DailyLimitVerified
            : settings.DailyLimitBasic;

        return context.TodayTotal + context.BillAmount > limit
            ? FraudResult.Reject("Daily limit exceeded")
            : FraudResult.Pass();
    }
}
```

### FraudChainBuilder.cs

```csharp
public static class FraudChainBuilder
{
    public static FraudHandler Build(
        FraudSettings settings,
        IAccountBlocker blocker)
    {
        var first = new BlockedAccountRule();

        first.SetNext(new VelocityRule(settings, blocker))
             .SetNext(new SingleAmountRule(settings))
             .SetNext(new DailyLimitRule(settings));

        return first;
    }
}
```

### Usage in PaymentOrchestrator

```csharp
var fraud = fraudChain.Handle(fraudContext);

if (!fraud.Passed)
    return Reject(payment, "FRAUD_REJECTED", fraud.Reason!);
```

## One note

The Chain of Responsibility pattern separates fraud checks into independent handlers connected in a specific order. It makes PayLink's fraud module easier to extend and test while keeping the payment orchestrator independent of individual fraud rules.