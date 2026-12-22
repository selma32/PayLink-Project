# Patterns and where they live in the repository

| Pattern | Owner | Folders | Main files |
|---|---|---|---|
| Pattern | Owner | Folders | Main files |
|---|---|---|---|
| State | Salma Fathy | `src/PayLink.Api/Payments/`, `tests/PayLink.Tests/Payments/` | `PaymentState.cs`, `PaymentStateMachine.cs`, `Payment.cs`, `PaymentStatusHistory.cs`, `PaymentStateMachineTests.cs` |
| Chain of Responsibility | Salma Fathy | `src/PayLink.Api/Fraud/`, `tests/PayLink.Tests/Fraud/` | `FraudHandler.cs`, `FraudChainBuilder.cs`, `BlockedAccountRule.cs`, `VelocityRule.cs`, `SingleAmountRule.cs`, `DailyLimitRule.cs` |`src/PayLink.Api/Integrations/`, `tests/PayLink.Tests/Integrations/` | `IBillerAdapter.cs`, `ElectroCoAdapter.cs`; note: `docs/patterns/adapter.md` |
| Factory | Salma Kandil | `src/PayLink.Api/Integrations/` | `BillerAdapterFactory.cs`; note: `docs/patterns/factory.md` |
| Strategy | Sohila Maher | `src/PayLink.Api/Fees/`, `tests/PayLink.Tests/Fees/` | `IFeeStrategy.cs`, `FixedFeeStrategy.cs`, `PercentageFeeStrategy.cs`, `TieredFeeStrategy.cs`, `FeeCalculator.cs`; note: `docs/patterns/strategy.md` |
