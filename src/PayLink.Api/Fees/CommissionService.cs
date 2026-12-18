using PayLink.Api.Data;

namespace PayLink.Api.Fees;

public class CommissionService(AppDbContext db, FeeCalculator calculator, AuditWriter audit)
{
    public Task<Commission?> CreditAsync(Guid paymentId) => throw new NotImplementedException();
}