
using PayLink.Api.Payments;

namespace PayLink.Api.Reconciliation;

public class ReconciliationService
{
    public IReadOnlyList<ReconciliationDifference> Compare(
        Guid settlementFileId,
        IEnumerable<Payment> payments,
        IEnumerable<SettlementEntry> entries)
    {
        
    var paymentReferences = payments
        .Select(payment => payment.Reference)
        .ToHashSet();   // to check if reference is there or not using contains

    var differences = new List<ReconciliationDifference>();

    foreach (var entry in entries)   // loop on all Settlement Entry
    {
        if (entry.SettlementFileId != settlementFileId)   // make sure it belongs to the required file, if it is not move past it
            continue; 

        if (!paymentReferences.Contains(entry.PaymentReference))  // discover the unkown entry "if the entry's reference not in our payments"
        {
            differences.Add(new ReconciliationDifference    // build a difference each has ""
            {
                Id = Guid.NewGuid(),
                SettlementFileId = settlementFileId,
                PaymentId = null,
                SettlementEntryId = entry.Id,
                DifferenceType = DifferenceType.UnknownEntry
            });
        }
    }

    return differences;

    }
}
