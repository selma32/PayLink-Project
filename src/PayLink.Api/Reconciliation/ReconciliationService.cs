using PayLink.Api.Payments;

namespace PayLink.Api.Reconciliation;

// Compares our payments with a biller's settlement entries and returns the differences.
// It never changes a payment: status and money changes belong to the Payments module.
public class ReconciliationService
{
    public IReadOnlyList<ReconciliationDifference> Compare(
        Guid settlementFileId,
        IEnumerable<Payment> payments,
        IEnumerable<SettlementEntry> entries)
    {
        var paymentList = payments.ToList();
        var paymentByReference = paymentList.ToDictionary(p => p.Reference);

        var fileEntries = entries
            .Where(e => e.SettlementFileId == settlementFileId)
            .ToList();

        var differences = new List<ReconciliationDifference>();

        foreach (var entry in fileEntries)
        {
            if (!paymentByReference.TryGetValue(entry.PaymentReference, out var payment))
            {
                differences.Add(Difference(settlementFileId, null, entry.Id, DifferenceType.UnknownEntry));
                continue;
            }

            // The biller settled a payment that PayLink did not complete.
            // A refused payment ends as Refunded, so that state counts too.
            if (payment.Status is PaymentState.Failed or PaymentState.Refunded or PaymentState.Rejected)
            {
                differences.Add(Difference(settlementFileId, payment.Id, entry.Id, DifferenceType.FailedButSettled));
                continue;
            }

            // We are unsure and the biller says it was paid: support must resolve it.
            if (payment.Status == PaymentState.Unknown && entry.Amount == payment.BillAmount)
            {
                differences.Add(Difference(settlementFileId, payment.Id, entry.Id, DifferenceType.UnknownSettled));
                continue;
            }

            // The biller amount is compared with BillAmount, not TotalAmount (which includes our fee).
            if (entry.Amount != payment.BillAmount)
            {
                differences.Add(Difference(settlementFileId, payment.Id, entry.Id, DifferenceType.AmountMismatch));
            }
        }

        var entryReferences = fileEntries.Select(e => e.PaymentReference).ToHashSet();

        foreach (var payment in paymentList.Where(p => !entryReferences.Contains(p.Reference)))
        {
            if (payment.Status == PaymentState.Completed)
                differences.Add(Difference(settlementFileId, payment.Id, null, DifferenceType.CompletedNotInFile));
            else if (payment.Status == PaymentState.Unknown)
                differences.Add(Difference(settlementFileId, payment.Id, null, DifferenceType.UnknownNotInFile));
        }

        return differences;
    }

    private static ReconciliationDifference Difference(
        Guid settlementFileId,
        Guid? paymentId,
        Guid? settlementEntryId,
        DifferenceType type)
        => new()
        {
            Id = Guid.NewGuid(),
            SettlementFileId = settlementFileId,
            PaymentId = paymentId,
            SettlementEntryId = settlementEntryId,
            DifferenceType = type
        };
}