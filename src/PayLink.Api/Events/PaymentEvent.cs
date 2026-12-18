namespace PayLink.Api.Events;

public enum PaymentEventKind { Completed, Failed, Processing }

public record PaymentEvent(Guid PaymentId, PaymentEventKind Kind);