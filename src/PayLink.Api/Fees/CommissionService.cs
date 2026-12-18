using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Accounts;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Fees;

public class CommissionService(AppDbContext db, FeeCalculator calculator, AuditWriter audit)
{
    // Call this when a payment becomes Completed. Safe to call twice.
    public async Task<Commission?> CreditAsync(Guid paymentId)
    {
        var existing = await db.Commissions.AsNoTracking().FirstOrDefaultAsync(c => c.PaymentId == paymentId);
        if (existing is not null) return existing;

        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId)
            ?? throw new InvalidOperationException($"Payment {paymentId} does not exist.");

        if (payment.Status != PaymentState.Completed || payment.AgentId is null) return null;

        var amount = calculator.CalculateAgentCommission(payment.FeeAmount);
        if (amount <= 0) return null;

        var agentWalletId = await db.Wallets
            .Where(w => w.UserId == payment.AgentId && w.WalletType == WalletType.Agent)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException($"Agent {payment.AgentId} has no wallet.");

        var feeWalletId = await db.Wallets
            .Where(w => w.WalletType == WalletType.FeeIncome && w.UserId == null && w.BillerId == null)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("The fee income wallet does not exist.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            // Fee income -> agent. Two entries that add up to zero.
            var transactionId = Guid.NewGuid();
            var debit = NewEntry(transactionId, feeWalletId, paymentId, -amount);
            var credit = NewEntry(transactionId, agentWalletId, paymentId, amount);
            db.LedgerEntries.AddRange(debit, credit);
            await db.SaveChangesAsync();                 // the credit entry gets its Id here

            var commission = new Commission
            {
                Id = Guid.NewGuid(),
                PaymentId = paymentId,
                AgentId = payment.AgentId.Value,
                LedgerEntryId = credit.Id,
                Rate = calculator.AgentCommissionRate,
                Amount = amount
            };
            db.Commissions.Add(commission);

            var text = amount.ToString("F2", CultureInfo.InvariantCulture);
            audit.Add(null, "COMMISSION", "Commission", commission.Id.ToString(),
                $"Agent commission of {text} EGP for payment {payment.Reference}",
                newValue: text, paymentReference: payment.Reference);

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return commission;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // two calls at the same moment: the other one won, so nothing is paid twice
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return await db.Commissions.AsNoTracking().FirstAsync(c => c.PaymentId == paymentId);
        }
    }

    private static LedgerEntry NewEntry(Guid transactionId, Guid walletId, Guid paymentId, decimal amount)
        => new()
        {
            TransactionId = transactionId,
            WalletId = walletId,
            PaymentId = paymentId,
            EntryType = LedgerEntryType.Commission,
            Bucket = BalanceBucket.Available,
            Amount = amount
        };
}