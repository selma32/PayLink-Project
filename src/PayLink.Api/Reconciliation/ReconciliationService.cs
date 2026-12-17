
using PayLink.Api.Payments;

namespace PayLink.Api.Reconciliation;

public class ReconciliationService
{
        
    public IReadOnlyList<ReconciliationDifference> Compare(
        Guid settlementFileId,
        IEnumerable<Payment> payments,
        IEnumerable<SettlementEntry> entries)
    {
        var paymentList = payments.ToList();

        var fileEntries = entries
            .Where(entry => entry.SettlementFileId == settlementFileId)
            .ToList();

        var paymentByReference = paymentList
            .ToDictionary(payment => payment.Reference);

        var differences = new List<ReconciliationDifference>();

        // Check every settlement entry.
        foreach (var entry in fileEntries)
        {
            if (!paymentByReference.TryGetValue(
                    entry.PaymentReference, out var matchingPayment))
            {
                differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(),
                    SettlementFileId = settlementFileId,
                    PaymentId = null,
                    SettlementEntryId = entry.Id,
                    DifferenceType = DifferenceType.UnknownEntry
                });

                continue;
            }
            // PayLink says the payment failed, but the biller reports it as settled.
            if (matchingPayment.Status == PaymentState.Failed)
            {
                differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(),
                    SettlementFileId = settlementFileId,
                    PaymentId = matchingPayment.Id,
                    SettlementEntryId = entry.Id,
                    DifferenceType = DifferenceType.FailedButSettled
                });

                continue;
            }

            // The biller settlement amount should match BillAmount,
            // not TotalAmount (which includes PayLink fees).
            if (entry.Amount != matchingPayment.BillAmount)
            {
                differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(),
                    SettlementFileId = settlementFileId,
                    PaymentId = matchingPayment.Id,
                    SettlementEntryId = entry.Id,
                    DifferenceType = DifferenceType.AmountMismatch
                });
            }
        }

        // Find completed payments missing from the settlement file.
        var entryReferences = fileEntries
            .Select(entry => entry.PaymentReference)
            .ToHashSet();

        foreach (var payment in paymentList)
        {
            if (payment.Status == PaymentState.Completed &&
                !entryReferences.Contains(payment.Reference))
            {
                differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(),
                    SettlementFileId = settlementFileId,
                    PaymentId = payment.Id,
                    SettlementEntryId = null,
                    DifferenceType = DifferenceType.CompletedNotInFile
                });
            }
        }

        return differences;
    }






    
}
