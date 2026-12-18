# Adapter Pattern

**Pattern:** Adapter  
**Owner:** Salma Kandil  
**Location:** `src/PayLink.Api/Integrations/`  
**Main files:** `IBillerAdapter.cs`, `ElectroCoAdapter.cs`, `AquaCoAdapter.cs`, and the corresponding biller clients.

## Problem

PayLink integrates with several external billers. Each biller exposes a different communication protocol and data format. For example, ElectroCo uses REST and JSON, while AquaCo uses XML.

If the payment workflow communicates directly with each provider's client, it becomes dependent on provider-specific implementation details. Adding another biller would require changing the payment workflow and introducing more provider-specific conditions.

## Code before

The following is a simplified illustration of the problem, not a verified copy of the original historical implementation:

```csharp
if (billerCode == "ELECTROCO")
{
    return await electroCoClient.PayAsync(
        paymentReference, accountNumber, amount, ct);
}

if (billerCode == "AQUACO")
{
    return await aquaCoClient.PayAsync(
        paymentReference, accountNumber, amount, ct);
}

throw new NotSupportedException();
```

The caller needs to know which client belongs to each biller and how to invoke it.

## AI prompt and answer

**Prompt (reconstructed):**

"Help me implement the Adapter pattern for biller integrations in PayLink. Different billers use different protocols, but the payment workflow should communicate with them through one common interface. Show me where to put the code and how to implement an ElectroCo adapter."

**Summary of answer:**

Create a common `IBillerAdapter` interface with inquiry, payment, and re-query operations. Each biller gets its own adapter implementing that interface. The adapter delegates the actual communication to its provider-specific client and returns a common `BillerResult`.

## Critique

**What worked well:**
- The payment workflow can use one common interface.
- Provider-specific HTTP, JSON, and XML details stay inside the integration module.
- A new biller can be added without rewriting the payment workflow.
- Cancellation tokens are passed through the adapter to the client.

**Limitations:**
- Every adapter must correctly translate its provider's response into the common `BillerResult`.
- Provider-specific features may not fit perfectly into the common interface.
- The adapter does not itself select which provider to use; that responsibility belongs to the factory or caller.

## Final code

The common interface:

```csharp
public interface IBillerAdapter
{
    string BillerCode { get; }

    Task<BillerResult> InquireAsync(
        string accountNumber,
        CancellationToken ct = default);

    Task<BillerResult> PayAsync(
        string paymentReference,
        string accountNumber,
        decimal amount,
        CancellationToken ct = default);

    Task<BillerResult> RequeryAsync(
        string paymentReference,
        CancellationToken ct = default);
}
```

Example: ElectroCo adapter:

```csharp
public class ElectroCoAdapter(ElectroCoClient client)
    : IBillerAdapter
{
    public string BillerCode => "ELECTROCO";

    public Task<BillerResult> InquireAsync(
        string accountNumber,
        CancellationToken ct = default) =>
        client.InquireAsync(accountNumber, ct);

    public Task<BillerResult> PayAsync(
        string paymentReference,
        string accountNumber,
        decimal amount,
        CancellationToken ct = default) =>
        client.PayAsync(paymentReference, accountNumber, amount, ct);

    public Task<BillerResult> RequeryAsync(
        string paymentReference,
        CancellationToken ct = default) =>
        client.RequeryAsync(paymentReference, ct);
}
```

## One note

The Adapter pattern separates PayLink's internal payment workflow from external biller protocols. This makes the integration module easier to extend and test because each provider's communication logic is isolated behind the same interface.

---
