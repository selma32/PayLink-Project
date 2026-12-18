namespace PayLink.Api.Payments;

public class InvalidStateTransitionException(PaymentState from, PaymentState to)
    : Exception($"Invalid state transition: {from} to {to}");

public class ServiceUnavailableException() : Exception("Service unavailable");