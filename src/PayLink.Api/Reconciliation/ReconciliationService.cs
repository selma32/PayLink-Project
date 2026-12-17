
using PayLink.Api.Payments;

namespace PayLink.Api.Reconciliation;

public class ReconciliationService
{
    public IReadOnlyList<ReconciliationDifference> Compare(
        Guid settlementFileId,
        IEnumerable<Payment> payments,
        IEnumerable<SettlementEntry> entries)
    {
        return Array.Empty<ReconciliationDifference>();
    }
}
