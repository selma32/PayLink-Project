using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Fraud;
using PayLink.Api.Accounts;

namespace PayLink.Api.Payments;

public class FraudContextProvider(AppDbContext db) : IFraudContextProvider
{
    public async Task<FraudContext> GetAsync(
        Guid customerId,
        decimal billAmount,
        CancellationToken ct = default)
    {
        // Get customer information
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == customerId, ct);

        if (user is null)
            throw new InvalidOperationException("Customer not found.");

        // Check customer verification level
        var isVerified =
            user.VerificationLevel == VerificationLevel.Verified;

        // Check whether the account is currently blocked
        var now = DateTime.UtcNow;

        var isBlocked =
            user.Status == AccountStatus.Blocked &&
            (user.BlockedUntil is null || user.BlockedUntil > now);

        // Get today's date boundaries
        var todayStart = now.Date;
        var tomorrowStart = todayStart.AddDays(1);

        // Payment states included in the daily total
        var billableStates = new[]
        {
            PaymentState.Initiated,
            PaymentState.FundsHeld,
            PaymentState.SentToBiller,
            PaymentState.Unknown,
            PaymentState.Completed
        };

        // Calculate today's total without the current payment
        var todayTotal = await db.Payments
            .AsNoTracking()
            .Where(p =>
                p.CustomerId == customerId &&
                p.CreatedAt >= todayStart &&
                p.CreatedAt < tomorrowStart &&
                billableStates.Contains(p.Status))
            .SumAsync(p => (decimal?)p.BillAmount, ct) ?? 0m;

        // Count payments created during the last 60 seconds
        var recentPaymentCount = await db.Payments
            .AsNoTracking()
            .CountAsync(p =>
                p.CustomerId == customerId &&
                p.CreatedAt >= now.AddSeconds(-60) &&
                p.CreatedAt <= now,
                ct);

        // Include the current payment once
        // The current payment is not yet stored in AppDbContext.
        recentPaymentCount++;

        // Build the fraud context
        return new FraudContext(
            customerId,
            billAmount,
            isBlocked,
            isVerified,
            todayTotal,
            recentPaymentCount);
    }
}