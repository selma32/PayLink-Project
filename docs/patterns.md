# Patterns and where they live in the repository

| Pattern | Owner | Folders | Main files |
|---|---|---|---|
| State | Salma Fathy | | |
| Chain of Responsibility | Salma Fathy | | |
| Adapter | Salma Kandil | `src/PayLink.Api/Integrations/`, `tests/PayLink.Tests/Integrations/` | `IBillerAdapter.cs`, `ElectroCoAdapter.cs`; note: `docs/patterns/adapter.md` |
| Factory | Salma Kandil | `src/PayLink.Api/Integrations/` | `BillerAdapterFactory.cs`; note: `docs/patterns/factory.md` |
| Strategy | Sohila Maher | `src/PayLink.Api/Fees/`, `tests/PayLink.Tests/Fees/` | `IFeeStrategy.cs`, `FixedFeeStrategy.cs`, `PercentageFeeStrategy.cs`, `TieredFeeStrategy.cs`, `FeeCalculator.cs`; note: `docs/patterns/strategy.md` |
