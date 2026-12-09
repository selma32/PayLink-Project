namespace PayLink.Api.Payments;

public enum PaymentState
{
    Initiated, FundsHeld, SentToBiller, Completed,
    Rejected, Failed, Unknown, Refunded

}

