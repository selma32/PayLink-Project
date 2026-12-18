# ADR 1: Architecture style for PayLink

Status: Accepted (updated for Phase 2 implementation)

## Context

PayLink is a FinTech wallet and bill-payment system implemented as one ASP.NET Core application. It contains several business areas, including Accounts and Wallet, Billers, Payments, Fees, Fraud Checks, Integrations, Notifications, Events, and Reconciliation.

The system needs clear module responsibilities and a maintainable way to communicate with external billers that use different protocols. The project is also developed by a small team, so the architecture should provide useful separation without introducing unnecessary distributed-system complexity.

## Options considered

1. **Traditional layered monolith**  
   Simple to build and deploy, but business areas can become tightly coupled as the application grows.

2. **Modular monolith with interfaces and adapters**  
   Keeps the application in one deployable unit while organizing its code into business modules. Interfaces and adapters help isolate dependencies and external systems.

3. **Microservices**  
   Allows services to be deployed and scaled independently, but introduces network communication, distributed operations, deployment complexity, and additional infrastructure.

## Decision

PayLink uses a **Modular Monolith**, applying **Hexagonal Architecture principles at selected boundaries**.

The application remains one ASP.NET Core application, while its business capabilities are organized into modules. Important dependencies are accessed through interfaces where this helps isolate implementation details.

Examples in the implementation include:

- `PaymentOrchestrator` coordinates the payment use case.
- `IBillerPayer` separates payment orchestration from the biller-payment implementation.
- `Integrations.BillerPayer` uses `IBillerAdapter` implementations to communicate with external billers.
- `IPaymentRepository` abstracts payment persistence from the orchestration logic.
- `IFeeStrategy` provides separate fee-calculation strategies.
- `IEventPublisher` abstracts event publishing from the event-bus implementation.

Microservices were not selected because the current project is deployed as one application and does not require independent service deployment. Splitting it into services would add operational and distributed-transaction complexity that is not justified by the current project scope.

## Consequences

### Positive consequences

- Related responsibilities are grouped into modules, making the codebase easier to understand and maintain.
- Biller adapters isolate external protocols and reduce the effect of provider-specific changes on payment orchestration.
- The payment use case depends on abstractions rather than directly depending on biller or persistence implementations.
- Fee strategies make it easier to introduce or change fee-calculation rules.
- The event-publishing abstraction leaves room to replace the current in-process implementation with a message broker in the future.

### Negative consequences and trade-offs

- All modules are deployed together; they cannot be independently deployed or scaled.
- Module boundaries are enforced mainly through code organization and dependency discipline, rather than separate processes.
- The current in-process event bus does not provide durable message storage. Events may be lost if the application stops before they are processed.
- Some implementation choices, such as selecting fee strategies in `FeeCalculator`, may need further refactoring as the number of rules grows.

## References

- `PaymentOrchestrator`
- `IBillerPayer` and `Integrations.BillerPayer`
- `IBillerAdapter`
- `IPaymentRepository`
- `IFeeStrategy` and `FeeCalculator`
- `IEventPublisher` and `InProcessEventBus`
