# Pattern note: Strategy

Pattern: Strategy. Code: `src/PayLink.Api/Fees/`. Tests: `tests/PayLink.Tests/Fees/`.

## Problem
The service fee depends on the service type: a fixed amount for electricity and water, a percentage with a
minimum for mobile top-up, and a tier for internet. The first versions of `FeeCalculator` put all of this in one
method as a chain of `if` statements. Each new fee rule meant editing that method, and every rule was tested
only through the whole method.

## Code before
```csharp
if (serviceType == "Electricity" || serviceType == "Water")
    return RoundFee(_settings.ElectricityWaterFixedFee);

if (serviceType == "MobileTopUp")
{
    decimal fee = amount * _settings.MobileTopUpPercentage;
    return RoundFee(Math.Max(fee, _settings.MobileTopUpMinimumFee));
}

if (serviceType == "Internet")
{
    return RoundFee(amount <= _settings.InternetThreshold
        ? _settings.InternetFeeAtOrBelowThreshold
        : _settings.InternetFeeAboveThreshold);
}

return 0m;
```

## AI prompt and answer
Prompt (prompt log entry 9): "okay lets do all of this one by one, u need to tell me the code, where to put it,
the commands needed", after asking for a checklist of what was done, missing and in need of improvement.
The checklist said the calculator was an `if` chain and not a Strategy.

Answer: an `IFeeStrategy` interface with three strategies, tests for each strategy written first (red), then the
strategies (green), then `FeeCalculator` choosing a strategy by service type (cleanup).

## Critique
- Good: each rule is small and has its own tests, so a rule can be changed without reading the others.
  The 28 tests that existed before the refactor still passed.
- Not fully solved: `FeeCalculator.ChooseStrategy` is still a `switch` on the service type, so adding a new
  service type still means editing it. The next step would be to register strategies by service type and let
  the calculator look them up.
- `TieredFeeStrategy` has one threshold and two fees. The database has a `FeeTiers` table that can hold more tiers,
  so the code is simpler than the data model.
- The promotion rule (zero fee for one biller between two dates) and the rounding stay in the calculator, because
  they apply to every strategy and are not part of how one fee is computed.
- A new strategy object is created on every call. It is cheap and has no state, so I kept it simple.

## Final code
```csharp
public interface IFeeStrategy
{
    decimal Calculate(decimal amount);
}

public class FixedFeeStrategy(decimal fee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => fee;
}

public class PercentageFeeStrategy(decimal percentage, decimal minimumFee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => Math.Max(amount * percentage, minimumFee);
}

public class TieredFeeStrategy(decimal threshold, decimal feeAtOrBelow, decimal feeAbove) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => amount <= threshold ? feeAtOrBelow : feeAbove;
}

// in FeeCalculator
private IFeeStrategy? ChooseStrategy(string serviceType) => serviceType switch
{
    "Electricity" or "Water" => new FixedFeeStrategy(_settings.ElectricityWaterFixedFee),
    "MobileTopUp" => new PercentageFeeStrategy(_settings.MobileTopUpPercentage, _settings.MobileTopUpMinimumFee),
    "Internet" => new TieredFeeStrategy(_settings.InternetThreshold,
        _settings.InternetFeeAtOrBelowThreshold, _settings.InternetFeeAboveThreshold),
    _ => null
};
```

## History
The commits show the order: `test(fees): red`, then `feat(fees): green`, then `refactor(fees)`.