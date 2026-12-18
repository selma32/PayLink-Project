namespace PayLink.Api.Payments;

// Holds the aggregated payment statistics for one day.
public class DailyPaymentTotals
{
    public int TotalPayments { get; set; }

    public int SuccessfulPayments { get; set; }

    public int FailedPayments { get; set; }

    public int PendingPayments { get; set; }

    public decimal TotalBillAmount { get; set; }

    public decimal TotalFees { get; set; }

    public decimal TotalAmount { get; set; }
}