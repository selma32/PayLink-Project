# Factory Pattern

**Pattern:** Factory  
**Owner:** Salma Kandil  
**Location:** `src/PayLink.Api/Integrations/`  
**Main file:** `BillerAdapterFactory.cs`

## Problem

After introducing a common adapter interface, PayLink still needs to select the correct adapter for a particular biller.

Without a central selection mechanism, different parts of the application might contain their own conditions for choosing ElectroCo, AquaCo, or another provider. This duplicates selection logic and makes adding billers harder.

## Code before

The following is a simplified illustration of the problem, not a verified copy of the original historical implementation:

```csharp
IBillerAdapter adapter;

switch (biller.Code)
{
    case "ELECTROCO":
        adapter = electroCoAdapter;
        break;

    case "AQUACO":
        adapter = aquaCoAdapter;
        break;

    default:
        throw new NotSupportedException();
}
```

Every caller would need to know how adapters are selected.

## AI prompt and answer

**Prompt (reconstructed):**

"Implement a Factory pattern for PayLink's biller adapters. The factory should receive the registered adapters through dependency injection, select the adapter matching the biller's code, and handle unsupported billers."

**Summary of answer:**

Create `BillerAdapterFactory`, inject `IEnumerable<IBillerAdapter>`, and provide a `GetAdapter` method that matches the requested biller's code. If no matching adapter exists, throw `NotSupportedException`.

## Critique

**What worked well:**
- Adapter selection is centralized.
- The factory depends on the common interface rather than concrete provider clients.
- Dependency injection makes it possible to register additional adapters.
- Unsupported billers produce a clear exception instead of silently selecting the wrong adapter.

**Limitations:**
- The current implementation uses `FirstOrDefault`, so duplicate registrations for the same biller code are not detected.
- Selection is based on exact biller-code matching.
- The factory does not create adapters itself; dependency injection constructs and supplies them.

## Final code

```csharp
using PayLink.Api.Billers;

namespace PayLink.Api.Integrations;

public class BillerAdapterFactory
{
    private readonly IEnumerable<IBillerAdapter> _adapters;

    public BillerAdapterFactory(
        IEnumerable<IBillerAdapter> adapters)
    {
        _adapters = adapters;
    }

    public IBillerAdapter GetAdapter(Biller biller)
    {
        var adapter = _adapters.FirstOrDefault(
            a => a.BillerCode == biller.Code);

        if (adapter == null)
            throw new NotSupportedException(
                $"No adapter registered for biller: {biller.Code}");

        return adapter;
    }
}
```

## One note

The Factory pattern centralizes adapter selection and keeps the rest of the application independent of concrete adapter classes. Combined with the Adapter pattern, it allows PayLink to support multiple billers through a consistent integration boundary.
