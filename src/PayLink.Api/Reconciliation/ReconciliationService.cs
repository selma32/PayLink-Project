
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
               differences.Add(CreateDifference(
                settlementFileId,
                paymentId: null,
                settlementEntryId: entry.Id,
                DifferenceType.UnknownEntry));

                continue;
            }
            // PayLink says the payment failed, but the biller reports it as settled.
            if (matchingPayment.Status == PaymentState.Failed)
            {
                differences.Add(CreateDifference(
                    settlementFileId,
                    matchingPayment.Id,
                    entry.Id,
                    DifferenceType.FailedButSettled));
                continue;
            }

            // PayLink says the payment is Unknown,
            // but the biller confirms that it was paid.
            if (matchingPayment.Status == PaymentState.Unknown &&
                entry.Amount == matchingPayment.BillAmount &&
                PaymentStateMachine.CanTransition(
                    matchingPayment.Status,
                    PaymentState.Completed))
            {
                matchingPayment.Status = PaymentState.Completed;
            }


            // The biller settlement amount should match BillAmount,
            // not TotalAmount (which includes PayLink fees).
            if (entry.Amount != matchingPayment.BillAmount)
            {
                differences.Add(CreateDifference(
                    settlementFileId,
                    matchingPayment.Id,
                    entry.Id,
                    DifferenceType.AmountMismatch));
            }
        }

        // Find completed payments missing from the settlement file.
        var entryReferences = fileEntries
            .Select(entry => entry.PaymentReference)
            .ToHashSet();
        // Resolve Unknown payments missing from the settlement file.
        foreach (var payment in paymentList)
        {
            if (payment.Status == PaymentState.Unknown &&
                !entryReferences.Contains(payment.Reference) &&
                PaymentStateMachine.CanTransition(
                    payment.Status,
                    PaymentState.Failed))
            {
                payment.Status = PaymentState.Failed;
            }
        }


        foreach (var payment in paymentList)
        {
            if (payment.Status == PaymentState.Completed &&
                !entryReferences.Contains(payment.Reference))
            {
                differences.Add(CreateDifference(
                    settlementFileId,
                    payment.Id,
                    settlementEntryId: null,
                    DifferenceType.CompletedNotInFile));
            }
        }

        return differences;
    }

        private static ReconciliationDifference CreateDifference(
        Guid settlementFileId,
        Guid? paymentId,
        Guid? settlementEntryId,
        DifferenceType differenceType)
        {
        return new ReconciliationDifference
            {
                Id = Guid.NewGuid(),
                SettlementFileId = settlementFileId,
                PaymentId = paymentId,
                SettlementEntryId = settlementEntryId,
                DifferenceType = differenceType
            };
        }





    
}
